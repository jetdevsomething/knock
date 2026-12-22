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
        GUIStyle small, centre, big;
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
            small = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            small.normal.textColor = new Color(0.9f, 0.87f, 0.8f);
            centre = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontSize = 17 };
            big = new GUIStyle(centre) { fontSize = 30, fontStyle = FontStyle.Bold };
        }

        void Label(Rect r, string text, GUIStyle style)
        {
            var old = style.normal.textColor;
            style.normal.textColor = new Color(0, 0, 0, 0.85f);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, style);
            style.normal.textColor = old;
            GUI.Label(r, text, style);
        }

        void OnGUI()
        {
            var house = House.I;
            if (house == null || house.Level == null || player == null) return;
            Styles();
            float w = Screen.width, h = Screen.height;

            // Crosshair
            GUI.color = new Color(1, 1, 1, 0.6f);
            GUI.DrawTexture(new Rect(w / 2 - 2, h / 2 - 2, 4, 4), white);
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
            Label(new Rect(16, 10, 900, 24), $"{player.Net.Name}   {where}   Relic: carrying {carried}, placed {placed}/{K.PieceCount}   Reunions: {house.Reunions.Value}", small);

            // Torch bar
            GUI.color = new Color(0, 0, 0, 0.5f);
            GUI.DrawTexture(new Rect(16, 38, 204, 14), white);
            GUI.color = player.Battery < 15f ? new Color(0.9f, 0.3f, 0.2f) : new Color(1f, 0.9f, 0.6f);
            GUI.DrawTexture(new Rect(18, 40, 200f * player.Battery / 100f, 10), white);
            GUI.color = Color.white;
            Label(new Rect(228, 33, 500, 24), player.Cranking ? "Winding... (loud)" : player.TorchLit ? "Torch on  [F]   Wind [hold C]" : "Torch off [F]   Wind [hold C]", small);

            // Room feel
            if (room >= 0 && room < house.Rot.Count && house.Rot[room] > 0)
            {
                string feel = house.Rot[room] switch { 1 => "Something here has changed.", 2 => "You shouldn't stay here.", _ => "GET OUT." };
                Label(new Rect(0, 70, w, 30), feel, centre);
            }

            // Dead
            if (player.Net.Dead.Value)
                Label(new Rect(0, h * 0.2f, w, 40), $"You are dead. Presence left: {player.Net.Presence.Value}", big);

            // Door prompt
            string prompt = player.Prompt(house);
            if (!string.IsNullOrEmpty(prompt)) Label(new Rect(0, h * 0.58f, w, 40), prompt, centre);

            // Messages
            float y = h - 40;
            for (int i = messages.Count - 1; i >= 0; i--)
            {
                float age = Time.time - messages[i].time;
                if (age > MessageLife) continue;
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01(MessageLife - age));
                Label(new Rect(16, y, w - 32, 26), messages[i].text, small);
                y -= 26;
            }
            GUI.color = Color.white;

            // End of run
            if (house.Phase.Value == 1) Label(new Rect(0, h * 0.3f, w, 50), "ESCAPED. A new house loads shortly.", big);
            if (house.Phase.Value == 2) Label(new Rect(0, h * 0.3f, w, 50), "EVERYONE IS GONE.", big);

            // Controls: shown for the first 20 seconds, and whenever the cursor is free.
            if (Time.time - startTime < 20f || Cursor.lockState != CursorLockMode.Locked)
            {
                const string controls =
                    "WASD move   Shift run   Mouse look\n" +
                    "E open / answer a knock      Hold E close quietly      G slam\n" +
                    "Q knock (tap a rhythm)      Hold R listen      X chalk mark\n" +
                    "F torch      Hold C wind torch (loud)      F1 debug      Esc free the mouse";
                GUI.color = new Color(0, 0, 0, 0.55f);
                GUI.DrawTexture(new Rect(w - 520, 8, 512, 88), white);
                GUI.color = Color.white;
                Label(new Rect(w - 512, 12, 500, 84), controls, small);
            }

            if (player.ShowDebug) DrawDebug(house, w);
        }

        void DrawDebug(House house, float w)
        {
            var sb = new StringBuilder("DEBUG (F1)\n");
            sb.Append($"Seed {house.Seed.Value}   Time {house.Now - house.RunStart.Value:0}s\n");
            foreach (var room in house.Level.Rooms)
            {
                sb.Append(room.foyer ? "Foyer" : $"Room {room.index}");
                sb.Append($" rot {house.Rot[room.index]}: ");
                foreach (int d in room.doors)
                {
                    var s = house.Doors[d];
                    string to = s.Link >= 0 ? house.Level.Doors[s.Link].room.ToString() : "-";
                    string state = s.Has(DoorState.Open) ? "open" : s.Has(DoorState.Fresh) ? "fresh" : "shut";
                    sb.Append($"[{"NESW"[house.Level.Doors[d].side]}->{to} {state}{(s.Has(DoorState.Knocked) ? " knock" : "")}] ");
                }
                sb.Append('\n');
            }
            GUI.color = new Color(0, 0, 0, 0.7f);
            GUI.DrawTexture(new Rect(8, 70, 720, 22 + 19 * (house.Level.Rooms.Count + 2)), white);
            GUI.color = Color.white;
            GUI.Label(new Rect(14, 74, 710, 600), sb.ToString(), small);
        }
    }
}
