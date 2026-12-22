using System.Collections;
using System.Linq;
using Knock;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>Hosts a real session in play mode and checks the core loop end to end.</summary>
public class HostSmokeTest
{
    static IEnumerator WaitFor(System.Func<bool> condition, float seconds, string what)
    {
        float t = 0f;
        while (!condition())
        {
            t += Time.unscaledDeltaTime;
            if (t > seconds) Assert.Fail("Timed out waiting for: " + what);
            yield return null;
        }
    }

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    [UnityTest]
    public IEnumerator HostRunsTheCoreLoop()
    {
        yield return null;
        var nm = NetworkManager.Singleton;
        Assert.IsNotNull(nm, "Bootstrap should create a NetworkManager");
        Assert.IsTrue(nm.StartHost(), "StartHost");

        yield return WaitFor(() => House.I != null && House.I.Level != null && LocalPlayer.I != null && House.I.Doors.Count > 0, 10f, "house and local player");
        var h = House.I;
        var level = h.Level;

        // The house
        Assert.AreEqual(K.RoomCount, level.Rooms.Count);
        Assert.AreEqual(level.Doors.Count, h.Doors.Count);
        Assert.AreEqual(3, level.Rooms[0].doors.Count, "foyer has 3 doors");
        for (int i = 0; i < h.Doors.Count; i++)
        {
            var s = h.Doors[i];
            if (s.Link < 0) continue;
            Assert.AreEqual(i, h.Doors[s.Link].Link, $"door {i} link is two-way");
            Assert.AreNotEqual(level.Doors[i].room, level.Doors[s.Link].room, "never links to its own room");
        }
        Assert.IsNotNull(Object.FindAnyObjectByType<MonsterNet>(), "monster spawned");
        Assert.AreEqual(K.PieceCount, h.Pieces.Count);
        Assert.AreEqual(0, LocalPlayer.I.Room, "player starts in the foyer");

        // Open a fresh foyer door
        int door = level.Rooms[0].doors.FirstOrDefault(d => h.Doors[d].Has(DoorState.Fresh) && h.Doors[d].Link >= 0);
        Assert.IsTrue(h.Doors[door].Has(DoorState.Fresh), "foyer has a fresh door");
        int other = h.Doors[door].Link;
        int otherRoom = level.Doors[other].room;
        h.OpenRpc(door);
        yield return WaitFor(() => h.Doors[door].Has(DoorState.Open), 3f, "door opens");
        Assert.IsTrue(h.Doors[other].Has(DoorState.Open), "far side opens too");

        // The portal shows the linked room
        yield return Frames(3);
        Assert.IsTrue(level.Doors[door].view.portal.enabled, "doorway shows the linked room");

        // Walk through the doorway
        var frame = level.Doors[door].frame;
        LocalPlayer.I.Teleport(frame.position + frame.forward * 0.4f, frame.eulerAngles.y + 180f);
        yield return Frames(2);
        LocalPlayer.I.TestMoveTo(frame.position - frame.forward * 0.1f);
        yield return Frames(3);
        Assert.AreEqual(otherRoom, LocalPlayer.I.Room, "stepping through lands in the linked room");

        // Close it: the link breaks on both sides
        h.CloseRpc(other, false);
        yield return WaitFor(() => !h.Doors[other].Has(DoorState.Open), 3f, "door closes");
        Assert.AreEqual(-1, h.Doors[other].Link);
        Assert.AreEqual(-1, h.Doors[door].Link);
        Assert.IsFalse(h.Doors[door].Has(DoorState.Fresh), "a closed door is no longer fresh");

        // Opening it again without a knock is refused
        h.OpenRpc(other);
        yield return Frames(5);
        Assert.IsFalse(h.Doors[other].Has(DoorState.Open), "a shut, used door stays locked");

        // Knock: it reaches a shut door somewhere else
        h.KnockRpc(other, 2);
        yield return WaitFor(() => Enumerable.Range(0, h.Doors.Count).Any(i => h.Doors[i].Has(DoorState.Knocked)), 3f, "a knock is routed");
        int knocked = Enumerable.Range(0, h.Doors.Count).First(i => h.Doors[i].Has(DoorState.Knocked));
        Assert.AreNotEqual(otherRoom, level.Doors[knocked].room, "knock goes to another room");

        // Slam jams the door
        h.OpenRpc(knocked); // answer it ourselves to link the two doors
        yield return WaitFor(() => h.Doors[knocked].Has(DoorState.Open), 3f, "answered knock opens");
        Assert.AreEqual(other, h.Doors[knocked].Link, "answering links the knocker's door");
        h.CloseRpc(other, true);
        yield return WaitFor(() => !h.Doors[other].Has(DoorState.Open), 3f, "slam closes");
        Assert.Greater(h.Doors[other].JamUntil, h.Now, "slammed door is jammed");

        // Death: everyone dead resets the house with a new seed
        int seed = h.Seed.Value;
        h.Kill(nm.LocalClientId);
        yield return WaitFor(() => h.Phase.Value == 2, 3f, "everyone dead");
        yield return WaitFor(() => h.Seed.Value != seed && h.Phase.Value == 0, 12f, "house resets");
        yield return WaitFor(() => !LocalPlayer.I.Net.Dead.Value, 3f, "player revived");
        yield return Frames(5);
        Assert.AreEqual(0, LocalPlayer.I.Room, "back in the foyer");
        Assert.AreEqual(h.Level.Doors.Count, h.Doors.Count, "new house is consistent");

        nm.Shutdown();
        yield return Frames(5);
    }
}
