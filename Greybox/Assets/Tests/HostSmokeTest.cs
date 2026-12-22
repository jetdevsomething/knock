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
        Assert.AreEqual(K.S.rooms.Length > 0 ? K.S.rooms.Length : 12, level.Rooms.Count, "one room per room prefab");
        Assert.AreEqual(level.Doors.Count, h.Doors.Count);
        Assert.AreEqual(3, level.Rooms[0].doors.Count, "foyer has 3 doors");
        foreach (var dd in level.Doors)
        {
            Assert.AreEqual(dd.room, level.RoomAt(level.Inside(dd.index, 0.6f)), $"door {dd.index} opens onto its own room's floor");
            Assert.AreEqual(dd.room, level.RoomAt(level.Inside(dd.index, 0.05f)), $"door {dd.index}'s threshold counts as its room");
        }
        foreach (var rd in level.Rooms)
            for (int k = 0; k < 20; k++)
                Assert.AreEqual(rd.index, level.RoomAt(level.RandomPoint(rd.index, 1f)), $"random points in room {rd.index} are in it");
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

        // Open a foyer door. It decides where it leads; one into the monster's room would be locked, so try the next.
        int door = -1;
        foreach (int d in level.Rooms[0].doors)
        {
            h.OpenRpc(d);
            yield return Frames(3);
            if (h.Doors[d].Has(DoorState.Open)) { door = d; break; }
            Assert.IsTrue(h.Doors[d].Has(DoorState.Locked), "a shut door that won't open is locked");
        }
        Assert.GreaterOrEqual(door, 0, "a foyer door into an empty room opens");
        int other = h.Doors[door].Link;
        int otherRoom = level.Doors[other].room;
        Assert.IsTrue(h.Doors[other].Has(DoorState.Open), "far side opens too");
        Assert.AreEqual(door, h.OpenStep(0, otherRoom, 1), "the way to the linked room is through the open door");
        Assert.AreEqual(other, h.OpenStep(otherRoom, 0, 3), "and back");
        Assert.IsTrue(h.Doors[other].Has(DoorState.Far), "only the opener's side shows a door leaf");
        Assert.IsFalse(h.Doors[door].Has(DoorState.Far));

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
        // Step away from the doorway, so reopening it below doesn't carry us through.
        LocalPlayer.I.Teleport(level.Rooms[otherRoom].center, 0f);
        yield return Frames(2);

        // Close it: the link breaks on both sides at once
        h.CloseRpc(other, false);
        yield return WaitFor(() => !h.Doors[other].Has(DoorState.Open), 3f, "door closes");
        Assert.AreNotEqual(other, h.Doors[door].Link, "the far side lets go at once");
        Assert.AreNotEqual(door, h.Doors[other].Link, "the near side lets go at once");

        // The door you shut holds from your side: no reopening it to re-roll
        Assert.IsTrue(h.Doors[other].Has(DoorState.Shut), "a door a player closes is shut from their side");
        h.OpenRpc(other);
        yield return Frames(3);
        Assert.IsFalse(h.Doors[other].Has(DoorState.Open), "a shut door won't reopen from the side that shut it");
        Assert.GreaterOrEqual(h.Doors[other].Link, 0, "the closed door decided again");
        Assert.AreNotEqual(0, level.Doors[h.Doors[other].Link].room, "it doesn't lead back to the room it just closed on");

        // The monster can't open a door with a living player behind it, and can open one into an empty room
        var mon = Object.FindAnyObjectByType<MonsterNet>();
        int intoMine = h.Doors[other].Link;
        int strangerRoom = Enumerable.Range(1, level.Rooms.Count - 1).First(r => r != otherRoom && r != level.Doors[intoMine].room && r != mon.Room);
        int strangerDoor = level.Rooms[strangerRoom].doors.First(d => !h.Doors[d].Has(DoorState.Open));
        int ourFree = level.Rooms[otherRoom].doors.First(d => d != other && !h.Doors[d].Has(DoorState.Open));
        h.Pair(strangerDoor, ourFree);
        Assert.IsTrue(h.PlayerBehind(strangerDoor), "a player is behind the stranger room's door");
        Assert.IsFalse(h.MonsterCanOpen(strangerDoor), "the monster can't open a door with a player behind it");
        int emptyRoom = Enumerable.Range(1, level.Rooms.Count - 1).First(r => r != otherRoom && r != strangerRoom && r != mon.Room);
        int emptyDoor = level.Rooms[emptyRoom].doors.First(d => !h.Doors[d].Has(DoorState.Open) && d != strangerDoor);
        int strangerOther = level.Rooms[strangerRoom].doors.First(d => d != strangerDoor && !h.Doors[d].Has(DoorState.Open));
        h.Pair(strangerOther, emptyDoor);
        Assert.IsTrue(h.MonsterCanOpen(strangerOther), "the monster can open a door into an empty room");

        // Leaving the room lets go of the shut: step into the foyer and back
        LocalPlayer.I.Teleport(level.Rooms[0].center, 0f);
        yield return WaitFor(() => !h.Doors[other].Has(DoorState.Shut), 3f, "the shut lets go once you leave the room");
        LocalPlayer.I.Teleport(level.Rooms[otherRoom].center, 0f);
        yield return Frames(3);

        // Locks: a foyer door paired into the player's room is locked; the player's side isn't (the foyer is empty)
        int mine = level.Rooms[otherRoom].doors.First(d => !h.Doors[d].Has(DoorState.Open));
        int foyerDoor = level.Rooms[0].doors.First(d => !h.Doors[d].Has(DoorState.Open));
        h.Pair(foyerDoor, mine);
        yield return Frames(3);
        Assert.AreEqual(otherRoom, LocalPlayer.I.Room, "still in the room we walked into");
        Assert.IsTrue(h.Doors[foyerDoor].Has(DoorState.Locked), "door into an occupied room is locked");
        Assert.IsFalse(h.Doors[mine].Has(DoorState.Locked), "door into an empty room is not locked");
        h.OpenRpc(foyerDoor);
        yield return Frames(5);
        Assert.IsFalse(h.Doors[foyerDoor].Has(DoorState.Open), "a locked door won't open without a knock");

        // Knock on the locked door: it's heard on the paired door, which can then be opened
        h.KnockRpc(foyerDoor, 2);
        yield return WaitFor(() => h.Doors[mine].Has(DoorState.Knocked), 3f, "the knock arrives on the paired door");
        h.OpenRpc(mine);
        yield return WaitFor(() => h.Doors[mine].Has(DoorState.Open), 3f, "a knocked door can be opened");
        Assert.AreEqual(foyerDoor, h.Doors[mine].Link, "opening it joins the knocker's door");
        Assert.IsTrue(h.Doors[foyerDoor].Has(DoorState.Far), "the side that opened keeps the leaf");

        // Slam closes at once and re-rolls; the slammed door can still be knocked on, heard wherever it now leads
        h.CloseRpc(mine, true);
        yield return WaitFor(() => !h.Doors[mine].Has(DoorState.Open), 3f, "slam closes");
        Assert.AreEqual(-1, h.Doors[foyerDoor].Link, "the slammed pair let go of each other");
        h.KnockRpc(mine, 1);
        yield return Frames(2);
        int heardOn = h.Doors[mine].Link;
        Assert.GreaterOrEqual(heardOn, 0, "knocking decided where the slammed door leads");
        Assert.AreNotEqual(0, level.Doors[heardOn].room, "not straight back to the foyer it was slammed on");
        yield return WaitFor(() => h.Doors[heardOn].Has(DoorState.Knocked), 3f, "a knock on a slammed door is heard");

        // Shutting a door on yourself halfway through the doorway puts you back in the room, not off the map
        int myRoom = LocalPlayer.I.Room;
        int halfDoor = level.Rooms[myRoom].doors.First(d => !h.Doors[d].Has(DoorState.Open));
        int elsewhere = Enumerable.Range(0, level.Doors.Count).First(d => level.Doors[d].room != myRoom && level.Doors[d].room != mon.Room && !h.Doors[d].Has(DoorState.Open));
        h.Link(halfDoor, elsewhere);
        yield return Frames(3);
        {
            var hf = level.Doors[halfDoor].frame;
            LocalPlayer.I.Teleport(hf.position + hf.forward * 0.02f + Vector3.up * 0.05f, hf.eulerAngles.y);
            yield return Frames(2);
            h.CloseRpc(halfDoor, true);
            yield return Frames(30);
            var lpPos = LocalPlayer.I.transform.position;
            int landed = LocalPlayer.I.Room;
            // Either side of the halfway line is fine: you end up in that room, on its floor, clear of the doorway.
            Assert.IsTrue(landed == myRoom || landed == level.Doors[elsewhere].room, $"in one of the two rooms after shutting the door on yourself (room {landed}, pos {lpPos})");
            Assert.Greater(lpPos.y, -0.5f, "didn't fall through the floor");
            var nearDoor = landed == myRoom ? hf : level.Doors[elsewhere].frame;
            Assert.Greater(nearDoor.InverseTransformPoint(lpPos).z, 0.4f, "moved clear of the doorway");
        }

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
