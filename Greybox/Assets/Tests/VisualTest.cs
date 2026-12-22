using System.Collections;
using System.IO;
using System.Linq;
using Knock;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>Hosts a session, walks through it and saves what the player's camera sees to Logs/shots.</summary>
public class VisualTest
{
    static string Dir => Path.Combine(Application.dataPath, "../Logs/shots");

    static void Shot(string name)
    {
        var cam = LocalPlayer.I.CameraTransform.GetComponent<Camera>();
        int w = Screen.width > 64 ? Screen.width : 960, h = Screen.height > 64 ? Screen.height : 540;
        var rt = new RenderTexture(w, h, 24);
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        cam.targetTexture = prev;
        RenderTexture.active = null;
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(Path.Combine(Dir, name + ".png"), tex.EncodeToPNG());
        // Average brightness, so the log tells us if a frame is just black.
        var px = tex.GetPixels32();
        double sum = 0;
        for (int i = 0; i < px.Length; i += 37) sum += (px[i].r + px[i].g + px[i].b) / 3.0;
        Debug.Log($"[SHOT] {name} {w}x{h} brightness {sum / (px.Length / 37.0):0.0} room {LocalPlayer.I.Room} pos {LocalPlayer.I.transform.position} camfwd {cam.transform.forward} portals {Object.FindObjectsByType<DoorView>(FindObjectsSortMode.None).Count(v => v.portal.enabled)}");
        Object.Destroy(tex);
        rt.Release();
    }

    static IEnumerator WaitFor(System.Func<bool> c, float s)
    {
        float t = 0;
        while (!c()) { t += Time.unscaledDeltaTime; if (t > s) Assert.Fail("timeout"); yield return null; }
    }

    static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

    static void Face(Vector3 target)
    {
        var p = LocalPlayer.I.transform.position;
        var d = target - p; d.y = 0;
        LocalPlayer.I.Teleport(p, Quaternion.LookRotation(d).eulerAngles.y);
    }

    [UnityTest]
    public IEnumerator WalkThroughAndCapture()
    {
        yield return null;
        var nm = NetworkManager.Singleton;
        Assert.IsTrue(nm.StartHost());
        yield return WaitFor(() => House.I != null && House.I.Level != null && LocalPlayer.I != null && House.I.Doors.Count > 0, 10f);
        yield return Frames(10);
        var h = House.I; var level = h.Level;

        Shot("01_spawn");
        int door = level.Rooms[0].doors[0];
        var frame = level.Doors[door].frame;
        LocalPlayer.I.Teleport(frame.position + frame.forward * 3f, 0);
        Face(frame.position);
        yield return Frames(3);
        Shot("02_shut_door");

        // Open the first foyer door that isn't locked (one into the monster's room would be).
        foreach (int d in level.Rooms[0].doors)
        {
            h.OpenRpc(d);
            yield return Frames(3);
            if (h.Doors[d].Has(DoorState.Open)) { door = d; break; }
        }
        frame = level.Doors[door].frame;
        LocalPlayer.I.Teleport(frame.position + frame.forward * 3f, 0);
        Face(frame.position);
        yield return new WaitForSeconds(1.5f);
        Shot("03_open_door_portal");

        LocalPlayer.I.Teleport(frame.position + frame.forward * 0.4f, 0);
        Face(frame.position);
        yield return Frames(2);
        LocalPlayer.I.TestMoveTo(frame.position - frame.forward * 0.1f);
        yield return Frames(5);
        Shot("04_after_crossing");
        Debug.Log($"[SHOT] far frame fwd {level.Doors[h.Doors[door].Link].frame.forward} foyer frame fwd {frame.forward}");
        int room = LocalPlayer.I.Room;
        var far = level.Doors[h.Doors[door].Link].frame;
        LocalPlayer.I.Teleport(far.position + far.forward * 3f, 0);
        Face(far.position);
        yield return Frames(3);
        Shot("05_looking_back");
        LocalPlayer.I.Teleport(far.position + far.forward * 1.5f + far.right * 1.2f, 0);
        Face(far.position);
        yield return Frames(3);
        Shot("05b_back_at_angle");
        LocalPlayer.I.Teleport(far.position + far.forward * 1f, 0);
        Face(far.position + far.forward * 10f);
        yield return Frames(3);
        Shot("06_room_" + room);

        var monster = Object.FindAnyObjectByType<MonsterNet>();
        monster.Pos.Value = level.Rooms[room].center; // it sees the player and comes
        yield return Frames(20);
        Face(monster.transform.position);
        yield return Frames(2);
        Shot("07_monster");

        nm.Shutdown();
        yield return Frames(5);
    }
}
