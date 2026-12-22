using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Only on the player you control. First-person movement, walking through open doorways into whatever room
    /// they lead to, the door verbs, and the wind-up torch.
    /// </summary>
    public class LocalPlayer : MonoBehaviour
    {
        public static LocalPlayer I;

        public int Room { get; private set; }
        public float Battery { get; private set; } = 100f;
        public bool TorchLit { get; private set; }
        public bool Cranking { get; private set; }
        public bool ShowDebug { get; private set; }
        public Transform CameraTransform => camT;
        public PlayerNet Net => net;

        PlayerNet net;
        CharacterController cc;
        Camera cam;
        Transform camT;
        Light torch;
        PortalRenderer portals;

        float yaw, pitch, fallSpeed;
        Vector3 prevPos;
        bool torchOn, placed;

        int lookDoor = -1;
        int holdDoor = -1;
        float holdStart;
        bool closeSent;
        int knockDoor = -1, knockCount;
        float lastTap, crankTimer;
        int stroke;
        float torchIntensity = 2.2f;
        bool almostFullPlayed;

        const float MouseSensitivity = 2f;

        public void Init(PlayerNet owner)
        {
            net = owner;
            I = this;

            // Turn off any other camera (the menu camera, or a default scene camera).
            foreach (var other in FindObjectsByType<Camera>(FindObjectsSortMode.None)) other.gameObject.SetActive(false);

            cc = gameObject.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.3f;

            // The camera sits on the prefab's Eye; the prefab's torch rides on the camera, at the same offset.
            camT = new GameObject("Player Camera").transform;
            camT.SetParent(transform, false);
            camT.localPosition = owner.Eye.localPosition;
            cam = camT.gameObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 60f;
            cam.fieldOfView = 75f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            camT.gameObject.AddComponent<AudioListener>();
            portals = camT.gameObject.AddComponent<PortalRenderer>();

            torch = owner.Torch;
            torch.transform.SetParent(camT, false); // keeps its local position and rotation: its offset from the eye
            torchIntensity = torch.intensity;
            torch.cullingMask &= ~(1 << PlayerNet.OwnBodyLayer); // your own body doesn't block your own beam
            torch.enabled = false;

            gameObject.AddComponent<Hud>().Init(this);
            LockCursor(true);
            prevPos = transform.position;
        }

        public void Teleport(Vector3 position, float newYaw)
        {
            if (cc) cc.enabled = false;
            transform.position = position;
            if (cc) cc.enabled = true;
            yaw = newYaw;
            // Face the new way at once: otherwise this frame renders from the new room facing the old way.
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            prevPos = position;
            fallSpeed = 0f;
            placed = true;
        }

        /// <summary>For automated tests: move without resetting doorway tracking, as if the player walked there.</summary>
        public void TestMoveTo(Vector3 position)
        {
            cc.enabled = false;
            transform.position = position;
            cc.enabled = true;
        }

        static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            var house = House.I;
            if (house == null || house.Level == null || house.Doors.Count != house.Level.Doors.Count) return;
            if (!placed) Teleport(house.Level.Spawn(0, (int)net.OwnerClientId), 0f); // joined mid-run

            if (KIn.Down(KeyCode.Escape)) LockCursor(false);
            bool menu = Cursor.lockState != CursorLockMode.Locked;
            if (menu && KIn.MouseLeftDown) LockCursor(true);
            if (KIn.Down(KeyCode.F1)) ShowDebug = !ShowDebug;
            if (KIn.Down(KeyCode.Minus) || KIn.Down(KeyCode.KeypadMinus)) { Sfx.Master -= 0.1f; Hud.Push($"Volume {Sfx.Master * 100f:0}%"); }
            if (KIn.Down(KeyCode.Equals) || KIn.Down(KeyCode.KeypadPlus)) { Sfx.Master += 0.1f; Hud.Push($"Volume {Sfx.Master * 100f:0}%"); }

            if (!menu) Look();
            Move(menu);
            CrossDoorways(house);
            KeepOutOfShutDoorways(house);
            Room = house.Level.RoomAt(transform.position);
            if (Room >= 0) lastRoom = Room;
            // Safety net: whatever happened, never fall forever.
            if (transform.position.y < -5f) Teleport(house.Level.Spawn(Mathf.Max(0, lastRoom), 0), yaw);
            portals.Room = Room;
            if (!menu) Interact(house);
            UpdateTorch(house);

            net.Pos.Value = transform.position;
            net.Yaw.Value = yaw;
            if (Mathf.Abs(net.Pitch.Value - pitch) > 0.5f) net.Pitch.Value = pitch; // looking up and down, for your torch on other screens
            net.TorchOn.Value = TorchLit;
        }

        void Look()
        {
            var d = KIn.MouseDelta * MouseSensitivity;
            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y, -85f, 85f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            camT.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        void Move(bool menu)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 dir = Vector3.zero;
            if (!menu)
            {
                dir = transform.forward * KIn.Axis(KeyCode.S, KeyCode.W) + transform.right * KIn.Axis(KeyCode.A, KeyCode.D);
                if (dir.sqrMagnitude > 1f) dir.Normalize();
            }
            float speed = KIn.Held(KeyCode.LeftShift) ? K.Sprint : K.Walk;
            fallSpeed = cc.isGrounded ? -1f : fallSpeed - 20f * Time.deltaTime;
            cc.Move((dir * speed + Vector3.up * fallSpeed) * Time.deltaTime);
        }

        int lastRoom = -1;

        /// <summary>
        /// A door shut while you stand in its doorway would push you out through the wall, off the floor.
        /// Instead you end up just inside the room whose door it is.
        /// </summary>
        void KeepOutOfShutDoorways(House house)
        {
            var level = house.Level;
            var pos = transform.position;
            int room = level.RoomAt(pos);
            if (room < 0) return;
            // The leaf reaches 0.19 m into the room, the player is 0.35 m wide: touching the door is 0.54 m out.
            const float inside = 0.45f, clear = 0.6f;
            foreach (int d in level.Rooms[room].doors)
            {
                if (house.Doors[d].Has(DoorState.Open)) continue;
                var frame = level.Doors[d].frame;
                var local = frame.InverseTransformPoint(pos);
                if (local.z >= inside || local.z < -0.8f || Mathf.Abs(local.x) > K.DoorW / 2f + 0.4f) continue;
                var target = frame.TransformPoint(new Vector3(Mathf.Clamp(local.x, -K.DoorW / 2f, K.DoorW / 2f), local.y, clear));
                cc.enabled = false;
                transform.position = target;
                cc.enabled = true;
                prevPos = target;
                return;
            }
        }

        /// <summary>Stepping out through an open doorway puts you just inside the room it is linked to.</summary>
        void CrossDoorways(House house)
        {
            var level = house.Level;
            var pos = transform.position;
            int room = level.RoomAt(prevPos);
            if (room >= 0)
            {
                foreach (int d in level.Rooms[room].doors)
                {
                    var s = house.Doors[d];
                    if (!s.Has(DoorState.Open) || s.Link < 0) continue;
                    var from = level.Doors[d].frame;
                    var before = from.InverseTransformPoint(prevPos);
                    var after = from.InverseTransformPoint(pos);
                    if (before.z >= 0f && before.z < 1.5f && after.z < 0f && Mathf.Abs(after.x) < K.DoorW / 2f + 0.25f)
                    {
                        var to = level.Doors[s.Link].frame;
                        Teleport(K.MapPoint(from, to, pos), K.MapYaw(from, to, yaw));
                        return;
                    }
                }
            }
            prevPos = pos;
        }

        void Interact(House house)
        {
            lookDoor = -1;
            if (Physics.Raycast(camT.position, camT.forward, out var hit, 2.6f, ~0, QueryTriggerInteraction.Collide))
            {
                var view = hit.collider.GetComponentInParent<DoorView>();
                if (view != null && house.Level.Doors[view.index].room == Room) lookDoor = view.index;
            }

            bool dead = net.Dead.Value;
            bool lookOpen = lookDoor >= 0 && house.Doors[lookDoor].Has(DoorState.Open);

            // E: open / answer. Hold E on an open door to close it quietly.
            if (KIn.Down(KeyCode.E) && lookDoor >= 0)
            {
                if (!lookOpen || dead) house.OpenRpc(lookDoor);
                else { holdDoor = lookDoor; holdStart = Time.time; closeSent = false; }
            }
            if (holdDoor >= 0 && (!KIn.Held(KeyCode.E) || lookDoor != holdDoor)) holdDoor = -1;
            if (holdDoor >= 0 && !closeSent && Time.time - holdStart >= K.SoftCloseTime)
            {
                house.CloseRpc(holdDoor, false);
                closeSent = true;
                holdDoor = -1;
            }

            // G: slam.
            if (KIn.Down(KeyCode.G) && lookOpen && !dead) house.CloseRpc(lookDoor, true);

            // Q: tap out a rhythm on a shut door. It's sent when you stop tapping.
            if (KIn.Down(KeyCode.Q) && lookDoor >= 0 && !lookOpen)
            {
                if (knockDoor != lookDoor) knockCount = 0;
                knockDoor = lookDoor;
                knockCount++;
                lastTap = Time.time;
                Sfx.Knock(house.Level.Inside(lookDoor, 0.15f) + Vector3.up * 1.3f, dead ? House.StyleHollow : House.StylePlayer);
            }
            if (knockCount > 0 && Time.time - lastTap > 0.7f)
            {
                house.KnockRpc(knockDoor, Mathf.Min(knockCount, 5));
                knockCount = 0;
            }

            // X: chalk mark.
            if (KIn.Down(KeyCode.X) && lookDoor >= 0) house.ChalkRpc(lookDoor);
        }

        void UpdateTorch(House house)
        {
            bool dead = net.Dead.Value;
            if (KIn.Down(KeyCode.F)) torchOn = !torchOn;

            bool rotting = Room >= 0 && Room < house.Rot.Count && house.Rot[Room] >= 2;
            if (torchOn && Battery > 0f) Battery = Mathf.Max(0f, Battery - K.BatteryDrain * (rotting ? 1.5f : 1f) * Time.deltaTime);

            // Hold C to wind the torch. It's loud.
            Cranking = KIn.Held(KeyCode.C) && !dead && Cursor.lockState == CursorLockMode.Locked;
            // The sound drives it: a stroke plays, and the next starts when it ends. At 90% it plays the
            // "almost full" stroke, and the torch only reaches 100% with the "full" one. Full: nothing more to wind.
            if (Cranking && Battery < 100f)
            {
                Battery = Mathf.Min(99.5f, Battery + K.CrankRate * Time.deltaTime);
                crankTimer -= Time.deltaTime;
                if (crankTimer <= 0f)
                {
                    var at = transform.position + Vector3.up * 1.2f;
                    if (almostFullPlayed && Battery >= 99f)
                    {
                        crankTimer = Sfx.RatchetFull(at);
                        Battery = 100f;
                    }
                    else if (!almostFullPlayed && Battery >= 90f)
                    {
                        crankTimer = Sfx.RatchetAlmostFull(at);
                        almostFullPlayed = true;
                    }
                    else crankTimer = Sfx.RatchetStroke(at, stroke++);
                    house.NoiseRpc(Room);
                }
            }
            else if (!Cranking) crankTimer = 0f; // the next press starts with a stroke at once
            if (Battery < 85f) almostFullPlayed = false;

            TorchLit = torchOn && Battery > 0f && !dead;
            torch.enabled = TorchLit;
            if (TorchLit) torch.intensity = torchIntensity * (Battery < 15f ? (Random.value < 0.15f ? 0.14f : 0.82f) : 1f);
        }

        /// <summary>What the HUD says about the door you're looking at.</summary>
        public string Prompt(House house)
        {
            if (lookDoor < 0) return null;
            var s = house.Doors[lookDoor];
            bool dead = net.Dead.Value;
            if (dead) return "[E] Drift through     [Q] Knock (uses presence)";
            if (s.Has(DoorState.Open))
            {
                if (holdDoor == lookDoor) return $"Closing quietly... {Mathf.Clamp01((Time.time - holdStart) / K.SoftCloseTime) * 100f:0}%";
                return "[Hold E] Close quietly     [G] Slam     [X] Chalk";
            }
            if (s.Has(DoorState.Knocked)) return "Someone knocked on this door.   [E] Let them in     [Q] Knock back";
            if (s.Has(DoorState.Shut)) return "SHUT from this side. It won't open until whoever shut it leaves the room.\n[Q] Knock (tap a rhythm)     [X] Chalk";
            if (s.Has(DoorState.Locked)) return "LOCKED. Someone or something is on the other side.\n[Q] Knock (tap a rhythm)     [X] Chalk";
            return "[E] Open     [Q] Knock     [X] Chalk";
        }

        void OnDestroy()
        {
            if (I == this) I = null;
            LockCursor(false);
        }
    }
}
