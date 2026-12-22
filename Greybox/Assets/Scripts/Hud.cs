using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Knock
{
    /// <summary>Plain on-screen text. No minimap and no meters beyond the torch: the design forbids them.</summary>
    public class Hud : MonoBehaviour
    {
        static readonly List<(string text, float time)> messages = new List<(string, float)>();
        const float MessageLife = 8f;

        public static void Push(string text)
        {
            messages.Add((text, Time.time));
            if (messages.Count > 6) messages.RemoveAt(0);
        }

        LocalPlayer player;
        GUIStyle small, centre, big, mono;
        Texture2D white;
        float startTime;

        public void Init(LocalPlayer local)
        {
            player = local;
            startTime = Time.time;
        }

        void Styles()
        {
            if (small != null) return;
            white = Texture2D.whiteTexture;
            small = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true };
            small.normal.textColor = new Color(0.95f, 0.92f, 0.85f);
            centre = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontSize = 24, fontStyle = FontStyle.Bold };
            big = new GUIStyle(centre) { fontSize = 40 };
            mono = new GUIStyle(small) { fontSize = 16, wordWrap = false };
        }

        /// <summary>A dark band behind text so it reads on any background.</summary>
        void Band(Rect r, float alpha = 0.55f)
        {
            GUI.color = new Color(0, 0, 0, alpha);
            GUI.DrawTexture(r, white);
            GUI.color = Color.white;
        }

        void Label(Rect r, string text, GUIStyle style)
        {
            var old = style.normal.textColor;
            style.normal.textColor = new Color(0, 0, 0, 0.9f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
            style.normal.textColor = old;
            GUI.Label(r, text, style);
        }

        void OnGUI()
        {
            var house = House.I;
            if (house == null || house.Level == null || player == null) return;
            Styles();
            // Everything is laid out for a 720p screen and scaled up to the real one.
            float scale = K.UiScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale, h = Screen.height / scale;

            // Crosshair
            GUI.color = new Color(1, 1, 1, 0.7f);
            GUI.DrawTexture(new Rect(w / 2 - 3, h / 2 - 3, 6, 6), white);
            GUI.color = Color.white;

            // Status
            int room = player.Room;
            string where = room == 0 ? "FOYER" : room < 0 ? "Doorway" : "Room " + room;
            int carried = 0, placed = 0;
            for (int i = 0; i < house.Pieces.Count; i++)
            {
                var p = house.Pieces[i];
                if (p.Delivered) placed++;
                else if (p.Carrier == player.Net.OwnerClientId) carried++;
            }
            Band(new Rect(8, 6, Mathf.Min(w - 16, 760), 64));
            Label(new Rect(16, 8, 760, 30), $"{player.Net.Name}   {where}   Relic: carrying {carried}, placed {placed}/{K.PieceCount}   Reunions: {house.Reunions.Value}", small);

            // Torch bar
            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(new Rect(16, 42, 204, 18), white);
            GUI.color = player.Battery < 15f ? new Color(0.9f, 0.3f, 0.2f) : new Color(1f, 0.9f, 0.6f);
            GUI.DrawTexture(new Rect(18, 44, 200f * player.Battery / 100f, 14), white);
            GUI.color = Color.white;
            Label(new Rect(232, 36, 520, 30), player.Cranking ? "Winding... (loud)" : player.TorchLit ? "Torch on  [F]   Wind [hold C]" : "Torch off  [F]   Wind [hold C]", small);

            // Room feel
            if (room >= 0 && room < house.Rot.Count && house.Rot[room] > 0)
            {
                string feel = house.Rot[room] switch { 1 => "Something here has changed.", 2 => "You shouldn't stay here.", _ => "GET OUT." };
                Label(new Rect(0, 84, w, 36), feel, centre);
            }

            // Dead
            if (player.Net.Dead.Value)
                Label(new Rect(0, h * 0.2f, w, 56), $"You are dead. Presence left: {player.Net.Presence.Value}", big);

            // Door prompt, under the crosshair
            string prompt = player.Prompt(house);
            if (!string.IsNullOrEmpty(prompt))
            {
                float ph = prompt.Contains("\n") ? 70 : 40;
                Band(new Rect(w * 0.1f, h * 0.58f - 4, w * 0.8f, ph + 8), 0.5f);
                Label(new Rect(0, h * 0.58f, w, ph), prompt, centre);
            }

            // Messages, newest at the bottom
            float y = h - 42;
            for (int i = messages.Count - 1; i >= 0; i--)
            {
                float age = Time.time - messages[i].time;
                if (age > MessageLife) continue;
                float a = Mathf.Clamp01(MessageLife - age);
                Band(new Rect(8, y - 2, w - 16, 34), 0.45f * a);
                GUI.color = new Color(1, 1, 1, a);
                Label(new Rect(16, y, w - 32, 30), messages[i].text, small);
                GUI.color = Color.white;
                y -= 36;
            }

            // End of run
            if (house.Phase.Value == 1) Label(new Rect(0, h * 0.3f, w, 60), "ESCAPED. A new house loads shortly.", big);
            if (house.Phase.Value == 2) Label(new Rect(0, h * 0.3f, w, 60), "EVERYONE IS GONE.", big);

            // Controls: shown for the first 20 seconds, and whenever the cursor is free.
            if (Time.time - startTime < 20f || Cursor.lockState != CursorLockMode.Locked)
            {
                const string controls =
                    "WASD move    Shift run    Mouse look\n" +
                    "E open / let in a knock    Hold E close quietly\n" +
                    "G slam    Q knock (tap a rhythm)    X chalk\n" +
                    "F torch    Hold C wind torch (loud)\n" +
                    "- / = volume    F1 debug    Esc free the mouse";
                float cw = Mathf.Min(500, w - 16);
                Band(new Rect(w - cw - 8, 6, cw, 150), 0.6f);
                Label(new Rect(w - cw, 10, cw - 12, 144), controls, small);
            }

            if (player.ShowDebug) DrawDebug(house, w);
            GUI.matrix = Matrix4x4.identity;
        }

        void DrawDebug(House house, float w)
        {
            var sb = new StringBuilder("DEBUG (F1)   Door model: " + K.DoorModel + "\n");
            sb.Append($"Seed {house.Seed.Value}   Time {house.Now - house.RunStart.Value:0}s   [side->room state]  ? = not decided yet\n");
            foreach (var room in house.Level.Rooms)
            {
                sb.Append(room.foyer ? "Foyer" : $"Room {room.index}");
                sb.Append($" rot {house.Rot[room.index]}: ");
                foreach (int d in room.doors)
                {
                    var s = house.Doors[d];
                    string to = s.Link >= 0 ? house.Level.Doors[s.Link].room.ToString() : "?";
                    string state = s.Has(DoorState.Open) ? "open" : s.Has(DoorState.Locked) ? "LOCKED" : s.Has(DoorState.Shut) ? "SHUT" : "shut";
                    sb.Append($"[{"NESW"[house.Level.Doors[d].side]}->{to} {state}{(s.Has(DoorState.Knocked) ? " knock" : "")}] ");
                }
                sb.Append('\n');
            }
            float lines = house.Level.Rooms.Count + 3;
            Band(new Rect(8, 76, Mathf.Min(w - 16, 900), 12 + 21 * lines), 0.75f);
            GUI.Label(new Rect(14, 80, 890, 21 * lines + 4), sb.ToString(), mono);
        }
    }
}
