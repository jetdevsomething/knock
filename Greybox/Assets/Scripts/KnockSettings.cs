using UnityEngine;

namespace Knock
{
    /// <summary>
    /// Every tuning number and the list of rooms, in one asset: Assets/Resources/KnockSettings.asset.
    /// Select it to edit it in the Inspector. Changes made during Play mode take effect at once
    /// (on the host, for rules) but are kept afterwards, as with any asset.
    /// </summary>
    [CreateAssetMenu(menuName = "KNOCK/Settings", fileName = "KnockSettings")]
    public class KnockSettings : ScriptableObject
    {
        [Header("House")]
        [Tooltip("Room prefabs that make up the house. The first is the foyer, where players start and bring the relic back.")]
        public RoomLayout[] rooms = new RoomLayout[0];
        [Tooltip("Shuffle the order of the non-foyer rooms with the seed (only changes their numbers).")]
        public bool shuffleRooms = true;
        [Tooltip("Write each room's number (and FOYER) on its floor. The HUD shows where you are either way.")]
        public bool showRoomNumbers = false;
        [Min(1)] public int pieceCount = 3;

        [Header("Doors")]
        [Tooltip("A shut door decides where it leads when a living player comes this close (m).")]
        [Min(0)] public float decideRadius = 4f;
        [Tooltip("How long a knock can be answered (s).")]
        [Min(0)] public float knockAnswerWindow = 12f;
        [Tooltip("Hold E this long to close a door quietly (s).")]
        [Min(0)] public float softCloseTime = 2f;

        [Header("Players")]
        [Min(0)] public float walk = 3.5f;
        [Min(0)] public float sprint = 6f;
        [Min(1)] public int startPresence = 6;
        [Tooltip("Players this far apart (m) for a while count as split up; meeting again counts as a reunion.")]
        [Min(0)] public float reunionApart = 20f;

        [Header("Torch")]
        [Tooltip("Battery lost per second while on (%).")]
        [Min(0)] public float batteryDrain = 2.2f;
        [Tooltip("Battery gained per second while cranking (%).")]
        [Min(0)] public float crankRate = 25f;

        [Header("Monster")]
        [Tooltip("Seconds it spends in a room before it heads for one of its doors (random between the two).")]
        public Vector2 roamEvery = new Vector2(15f, 30f);
        [Tooltip("Chance it closes an open door behind it after walking through.")]
        [Range(0, 1)] public float closeBehindChance = 0.5f;
        [Tooltip("Chance it leaves a door it opened standing open behind it.")]
        [Range(0, 1)] public float leaveOpenChance = 0.35f;
        [Tooltip("When it closes a door behind it, chance it slams it rather than easing it shut.")]
        [Range(0, 1)] public float slamChance = 0.35f;
        [Tooltip("It spots a player through an open doorway this far away (metres, its distance to the doorway plus yours).")]
        [Min(0)] public float sightRange = 14f;
        [Tooltip("Chance that, when nobody answers its knock, it bursts the door open and comes in instead of giving up.")]
        [Range(0, 1)] public float bargeChance = 0.6f;
        [Tooltip("Seconds after its knock before it bursts in, if nobody has answered (random between the two).")]
        public Vector2 bargeAfter = new Vector2(4f, 8f);
        [Tooltip("Seconds between its own knocks (random between the two).")]
        public Vector2 knockEvery = new Vector2(35f, 60f);
        [Min(0)] public float chaseSpeed = 4.6f;
        [Tooltip("Speed when it walks to a door to knock on it or open it.")]
        [Min(0)] public float doorWalkSpeed = 2.5f;
        [Min(0)] public float wanderSpeed = 1.2f;
        [Tooltip("Seconds it stands still after it appears or spots you, so you can turn and run.")]
        [Min(0)] public float windup = 1f;
        [Tooltip("Seconds it lingers behind a door shut on it before it gives up.")]
        [Min(0)] public float giveUpAfter = 3f;
        [Tooltip("Seconds it rests after a kill when nobody else is in the room.")]
        [Min(0)] public float restAfterKill = 4f;

        [Header("Lighting")]
        [Tooltip("Each room's lamp gets a random brightness from 0 (dark) to this. 1 = as built.")]
        [Range(0, 2)] public float roomLightMax = 0.5f;
        [Tooltip("How many rooms are dark. 1 = brightness spread evenly; 3 = most rooms near 0, a few bright; higher = darker still.")]
        [Range(1, 8)] public float roomLightBias = 3f;
        [Tooltip("Light everywhere, even in dark rooms. 1 = as built.")]
        [Range(0, 1)] public float ambientLight = 0.3f;
        [Tooltip("How far each lamp reaches, as a share of the room's size. Above 1 the light fades smoothly all the way to the walls instead of ending in a circle.")]
        [Range(0.5f, 3)] public float lampReach = 1.4f;
        [Tooltip("Lamps cast soft shadows from players, the monster and furniture.")]
        public bool lampShadows = true;
        [Range(0, 1)] public float lampShadowStrength = 0.85f;

        [Header("Room rot (seconds a room stays empty)")]
        [Min(0)] public float rotUnease = 45f;
        [Min(0)] public float rotWrong = 90f;
        [Min(0)] public float rotRot = 150f;

        [Header("Sound")]
        [Tooltip("Loudness every sound is levelled to (active RMS). Higher is louder.")]
        [Range(0.01f, 0.5f)] public float loudness = 0.06f;
        [Tooltip("Overall volume, 0-1. Players change theirs in game with - and = (kept between sessions).")]
        [Range(0, 1)] public float masterVolume = 0.6f;
        [Tooltip("Chase music volume relative to the other sounds.")]
        [Range(0, 1)] public float musicVolume = 0.75f;
        [Tooltip("Seconds the chase music takes to fade in or out.")]
        [Min(0)] public float musicFade = 0.5f;
        [Tooltip("Music for the player being chased. Loops; a silent stretch at its end is cut off. Empty: Resources/Sounds/chase-music.")]
        public AudioClip chaseMusic;
        [Tooltip("Sounds carry through this many open doors in a row. Each room further away is quieter.")]
        [Range(0, 6)] public int soundThroughDoors = 3;

        static KnockSettings current;

        /// <summary>The settings asset, or the defaults if it's missing.</summary>
        public static KnockSettings I
        {
            get
            {
                if (current == null)
                {
                    current = Resources.Load<KnockSettings>("KnockSettings");
                    if (current == null)
                    {
                        Debug.LogWarning("KNOCK: Assets/Resources/KnockSettings.asset is missing; using default settings. Run KNOCK > Build Room Prefabs.");
                        current = CreateInstance<KnockSettings>();
                    }
                }
                return current;
            }
        }
    }
}
