using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDK3.StringLoading;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common;
using VRC.Udon.Common.Interfaces;

/// <summary>
/// Tiered admin panel (Admin / Mod / VIP): go to, bring, send to spawn, freeze, mute, jail,
/// per-player speed and avatar size, reset pickups, world announcements, action log.
/// Put on ONE GameObject. Manual sync; all state lives on this object.
/// Freeze / mute / jail / speed / size are stored by display name, so rejoining doesn't clear them.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class UdonAdminSystem : UdonSharpBehaviour
{
    // ---- permission ids (the UI builder uses these to hide buttons per tier) ----
    public const int P_GOTO = 0;
    public const int P_BRING = 1;
    public const int P_SPAWN = 2;
    public const int P_FREEZE = 3;
    public const int P_MUTE = 4;
    public const int P_JAIL = 5;
    public const int P_SPEED = 6;
    public const int P_SIZE = 7;
    public const int P_ANNOUNCE = 8;
    public const int P_PICKUPS = 9;
    public const int P_CLEARALL = 10;
    public const int P_LOG = 11;
    public const int P_MESSAGE = 12;
    public const int P_TEXTBOX = 13; // announcement/message text box: shown if you can do either
    public const int P_ADMINROOM = 14;
    public const int P_NOCLIP = 15;
    public const int P_PROMOTE = 16;
    public const int P_JUMP = 17;
    public const int P_GRAV = 18;
    public const int P_SPECTATE = 19;
    public const int P_VIPROOM = 20;
    public const int P_TIMEOUT = 21; // timeout number field: shown if you can use any timed action

    const int CMD_BRING = 1;
    const int CMD_SPAWN = 2;
    const int CMD_MESSAGE = 3;
    const int CMD_NOTICE = 4; // private notice from the system (jail reason, rank change)

    const int ACT_CLEARALL = 1;
    const int ACT_PICKUPS = 2;

    [Header("Tiers (VRChat display names, case-insensitive)")]
    [Tooltip("Owner rank: above Admin. Owners can't be promoted into, and nobody can demote or restrict an Owner.")]
    public string[] ownerNames;
    public string[] adminNames;
    public string[] modNames;
    public string[] vipNames;
    public bool instanceOwnerIsAdmin = true;
    public bool masterIsAdmin = false;

    [Header("Auto-jail (hardcoded). Anyone listed here is jailed whenever they are in the instance. Ranked players are exempt.")]
    public string[] autoJailNames;

    [Header("Ranks file (optional, merged with the hardcoded lists above)")]
    [Tooltip("Lines like  admin: Name   mod: Name   vip: Name   jail: Name   (# starts a comment). Baked into the world at upload.")]
    public TextAsset ranksFile;
    [Tooltip("Same format, hosted online (pastebin.com/raw/..., gist.githubusercontent.com, *.github.io). Editable without re-uploading the world.")]
    public VRCUrl ranksUrl;
    [Tooltip("0 = load once when joining. Otherwise re-download every N minutes (minimum 0.5).")]
    public float reloadMinutes = 0f;

    [Header("Minimum tier per action (1 = VIP, 2 = Mod, 3 = Admin, 4 = Owner)")]
    [Range(1, 4)] public int tierGoto = 1;
    [Range(1, 4)] public int tierBring = 2;
    [Range(1, 4)] public int tierSpawn = 2;
    [Range(1, 4)] public int tierFreeze = 2;
    [Range(1, 4)] public int tierMute = 2;
    [Range(1, 4)] public int tierJail = 2;
    [Range(1, 4)] public int tierSpeed = 2;
    [Range(1, 4)] public int tierSize = 2;
    [Tooltip("Tier allowed to change their OWN speed / size")]
    [Range(1, 4)] public int tierSelfEffects = 1;
    [Range(1, 4)] public int tierAnnounce = 2;
    [Tooltip("Private message to one selected player")]
    [Range(1, 4)] public int tierMessage = 2;
    [Tooltip("Teleport yourself to the admin room")]
    [Range(1, 4)] public int tierAdminRoom = 2;
    [Tooltip("Players at this tier or above spawn and respawn at the Staff Spawn Point")]
    [Range(1, 4)] public int tierStaffSpawn = 3;
    [Range(1, 4)] public int tierPickups = 3;
    [Range(1, 4)] public int tierClearAll = 3;
    [Range(1, 4)] public int tierLog = 2;
    [Tooltip("Collider-toggle noclip (local to the player using it)")]
    [Range(1, 4)] public int tierNoclip = 3;
    [Tooltip("Promote / demote other players for the rest of the instance (or for N minutes)")]
    [Range(1, 4)] public int tierPromote = 3;
    [Range(1, 4)] public int tierJump = 2;
    [Range(1, 4)] public int tierGrav = 2;
    [Range(1, 4)] public int tierSpectate = 2;
    [Tooltip("Minimum tier that can use the VIP room (0 = everyone)")]
    [Range(0, 4)] public int tierVipRoom = 1;

    [Header("World references (assign in the scene)")]
    [Tooltip("Where jailed players are sent")]
    public Transform jailPoint;
    public float jailRadius = 4f;
    [Tooltip("Where the Admin Room button sends you (an empty GameObject inside your admin room)")]
    public Transform adminRoomPoint;
    [Tooltip("Where players at tierStaffSpawn or above spawn and respawn instead of the world spawn. Leave empty to turn this off.")]
    public Transform staffSpawnPoint;
    [Tooltip("Seconds after joining during which the staff spawn can still apply (covers a rank file that loads late)")]
    public float staffSpawnWindow = 20f;
    public bool releaseToSpawn = true;
    [Tooltip("Pickups to reset (need VRCObjectSync). Use Tools > Udon Admin System > Assign Scene Pickups")]
    public VRCObjectSync[] objectSyncs;
    [Tooltip("Where the VIP Room button / door sends players who meet tierVipRoom")]
    public Transform vipRoomPoint;
    [Tooltip("World geometry roots whose colliders are switched off while noclip is on (this player only)")]
    public GameObject[] noclipRoots;
    [Tooltip("Up/down speed while noclipping (E or Space = up, Q or Ctrl = down, right thumbstick in VR)")]
    public float noclipVerticalSpeed = 4f;
    [Tooltip("Go back to where you started when noclip is turned off")]
    public bool noclipReturnOnExit = true;
    [Tooltip("Ask for confirmation before Clear All and Reset Pickups")]
    public bool confirmDestructive = true;
    [Tooltip("While spectating: lock your view to the way the spectated player faces. Off = you can look around freely.")]
    public bool spectateMatchFacing = false;
    [Tooltip("While spectating: how far behind the spectated player you follow (metres, 0 = at their position)")]
    public float spectateDistance = 1.5f;
    [Tooltip("The camera that renders the spectated player's view into the panel (created by the prefab builder)")]
    public Camera spectateCamera;
    [Tooltip("On: Spectate shows the player's view on the panel through the camera and you stay where you are. Off (or no camera assigned): you teleport to follow them instead.")]
    public bool spectateWithCamera = true;

    [Header("UI (filled in by the prefab builder)")]
    // One entry per panel (world panel, handheld-menu panel, ...). Extra panels are added with
    // Tools > Udon Admin System > Register Selected Panel Copy.
    public GameObject[] adminPanels;
    public Text[] tierLabels;
    public Text[] selectedLabels;
    public Text[] statusLabels;
    public Text[] msgLabels;
    public Slider[] speedSliders;
    public Text[] speedLabels;
    public Slider[] sizeSliders;
    public Text[] sizeLabels;
    public InputField[] announceInputs;
    public Text[] logLabels;
    public ScrollRect[] logScrolls;
    public RectTransform[] logContents;
    public Slider[] jumpSliders;
    public Text[] jumpLabels;
    public Slider[] gravSliders;
    public Text[] gravLabels;
    public InputField[] minutesInputs;
    public GameObject[] confirmGroups;
    public Text[] confirmLabels;
    public GameObject[] spectateViews;  // the picture of the watched player's view (one per panel)
    public GameObject[] spectateHints;  // the "select a player" text shown instead (one per panel)
    public Text[] spectateTitles;       // "SPECTATE CAM" / "WATCHING: name" (one per panel)

    // Player dropdown: a scrollable custom list, since Unity's Dropdown can't be filled with players from Udon.
    public const int LIST_ROWS = 40;
    public const float LIST_ROW_HEIGHT = 40f;
    public GameObject[] dropdownLists; // one per panel
    public ScrollRect[] listScrolls;   // one per panel
    public RectTransform[] listContents; // one per panel
    public GameObject[] rowObjects;    // LIST_ROWS per panel, panel by panel
    public Text[] rowTexts;            // LIST_ROWS per panel, panel by panel

    [Header("Role colours (player names)")]
    public Color colorOwner = new Color(0.85f, 0.45f, 1f);
    public Color colorAdmin = new Color(1f, 0.4f, 0.4f);
    public Color colorMod = new Color(0.4f, 0.8f, 1f);
    public Color colorVip = new Color(1f, 0.85f, 0.3f);
    public Color colorNone = Color.white;
    public GameObject announceCanvas;
    public Text announceBannerText;
    public GameObject[] gateObjects;
    public int[] gatePerms;

    [Header("Your own objects: hidden from anyone below this rank (no pairing needed)")]
    [Tooltip("Shown to VIPs and everyone above them")]
    public GameObject[] visibleToVip;
    [Tooltip("Shown to Mods and above")]
    public GameObject[] visibleToMod;
    [Tooltip("Shown to Admins and above")]
    public GameObject[] visibleToAdmin;
    [Tooltip("Shown to Owners only")]
    public GameObject[] visibleToOwner;

    [Header("Settings")]
    public float bringDistance = 1.5f;
    public float defaultVoiceGain = 15f;
    [Tooltip("Restored when someone is unmuted (VRChat's default is 25)")]
    public float defaultVoiceFar = 25f;
    public float announceSeconds = 6f;
    [Tooltip("How far in front of the player's face the banner floats (metres)")]
    public float bannerDistance = 1f;
    [Tooltip("How far above eye level the banner floats (metres)")]
    public float bannerHeight = 0.2f;
    [Tooltip("World scale of the banner canvas (700 x 160 px canvas)")]
    public float bannerScale = 0.0012f;
    public int maxLogLines = 60;
    public int shownLogLines = 16;

    [Header("Security")]
    [Tooltip("Receivers check that whoever changed the synced state had the tier for it, using their OWN tier lists, and revert changes that fail. Stops other players' modified clients from freezing, jailing or messaging people.")]
    public bool verifySenders = true;
    [Tooltip("On: a player who joins late only accepts the instance's existing state from an owner who has a tier. Off: accept it from anyone, so manual freezes/mutes/jails survive when all staff have left.")]
    public bool strictInitialSync = false;

    [Header("Debug")]
    [Tooltip("Lets you freeze / mute / jail YOURSELF (select yourself with the Me button). Leave off for a real world.")]
    public bool debugAllowSelfTarget = false;
    [Tooltip("Lets you target players of equal or higher tier (needed when testing with two clients on one account).")]
    public bool debugIgnoreTierRule = false;
    [Tooltip("Writes sync / command activity to the Unity Console (ClientSim) or the VRChat output log.")]
    public bool debugLog = false;

    // ---- synced state ----
    [UdonSynced] string[] frozenNames = new string[0];
    [UdonSynced] string[] mutedNames = new string[0];
    [UdonSynced] string[] jailedNames = new string[0];
    [UdonSynced] string[] fxNames = new string[0];
    [UdonSynced] float[] fxSpeed = new float[0];   // 1 = default
    [UdonSynced] float[] fxSize = new float[0];    // 0 = not forced, otherwise eye height in meters
    [UdonSynced] float[] fxJump = new float[0];    // -1 = not forced, otherwise jump impulse
    [UdonSynced] float[] fxGrav = new float[0];    // -1 = not forced, otherwise gravity strength (1 = normal)
    [UdonSynced] string[] timerKeys = new string[0]; // "f:name" "m:name" "j:name" "p:name" (timed entries only)
    [UdonSynced] double[] timerExp = new double[0];  // server time (seconds) when each timer ends
    [UdonSynced] string[] promoNames = new string[0]; // temporary rank overrides (promotions and demotions)
    [UdonSynced] int[] promoTiers = new int[0];
    [UdonSynced] string logText = "";
    [UdonSynced] int cmdSerial;
    [UdonSynced] int cmdType;
    [UdonSynced] string cmdTarget = "";
    [UdonSynced] string cmdText = "";
    [UdonSynced] Vector3 cmdPos;
    [UdonSynced] float cmdYaw;
    [UdonSynced] int announceSerial;
    [UdonSynced] string announceText = "";

    // ---- local state ----
    int selectedId = -1;
    int myTier;
    int lastRankTier = -1;
    float startTime;
    bool gotFirstSync;
    int lastCmdSerial;
    int lastAnnounceSerial;
    bool localFrozen;
    bool localJailed;
    bool speedForced;
    float baseWalk;
    float baseRun;
    float baseStrafe;
    bool sizeForced;
    float savedEyeHeight;
    float appliedSize;
    float tick;
    float announceTimer;
    float msgTimer;
    float reloadTimer;
    bool widgetsInit;
    float speedValue = 1f;   // shared by every panel's speed slider
    float sizeValue = 1.3f;  // shared by every panel's size slider
    string inputValue = "";  // shared by every panel's text box
    string[] appliedMuted = new string[0]; // players whose voice I have already silenced
    int[] listIds = new int[0];            // player ids shown in the dropdown
    int listPage;
    bool dropdownOpen;
    bool staffSpawnDone;
    float jumpValue = 3f;    // shared by every panel's jump slider
    float gravValue = 1f;    // shared by every panel's gravity slider
    string minutesText = ""; // shared by every panel's timeout box
    bool jumpForced;
    float baseJump;
    bool gravForced;
    float baseGrav;
    float gravForcedValue = -1f;
    int lastActiveTimers;
    string lastLogShown = "";
    bool noclipOn;
    Collider[] noclipCols = new Collider[0];
    bool[] noclipWasOn = new bool[0];
    Vector3 noclipStartPos;
    Quaternion noclipStartRot;
    bool spectating;
    bool spectateCamMode;
    int lastCamTitleId = -1;
    int spectateId = -1;
    Vector3 spectateReturnPos;
    Quaternion spectateReturnRot;
    int pendingAction;
    float pendingTimer;
    float lastJumpTime = -10f;
    int lastJumpFrame = -1;
    string[] assetEntries = new string[0]; // parsed from ranksFile
    string[] urlEntries = new string[0];   // parsed from the last successful URL download

    void Start()
    {
        startTime = Time.time;
        EnsureState();

        // The banner floats in front of each player's face in world space. Detach it from the prefab so a
        // scaled, moving or hidden parent (e.g. a handheld menu) can't shrink or hide it.
        if (announceCanvas != null)
        {
            announceCanvas.transform.SetParent(null);
            announceCanvas.transform.localScale = Vector3.one * bannerScale;
        }

        if (spectateCamera != null)
        {
            // a camera under a scaled or moving parent can render wrongly, so detach it; it only runs while watching
            spectateCamera.transform.SetParent(null);
            spectateCamera.enabled = false;
        }
        SetActives(spectateViews, false);

        if (ranksFile != null) assetEntries = ParseRanks(ranksFile.text);
        RefreshAdminUI();
        UpdateUI();
        ReloadRanks();
    }

    // ================= Ranks file (TextAsset + optional URL) =================

    // Lines: "admin: Name", "mod: Name", "vip: Name", "jail: Name". '#' or '//' starts a comment.
    // Returns lowercase entries like "3:name" (admin), "2:name" (mod), "1:name" (vip), "j:name" (auto-jail).
    string[] ParseRanks(string text)
    {
        if (text == null) return new string[0];
        if (text.Length > 0 && (int)text[0] == 0xFEFF) text = text.Substring(1); // strip BOM
        string[] lines = text.Split('\n');
        string[] result = new string[lines.Length];
        int count = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//")) continue;
            int c = line.IndexOf(':');
            if (c <= 0) continue;
            string rank = line.Substring(0, c).Trim().ToLower();
            string name = line.Substring(c + 1).Trim().ToLower();
            if (name.Length == 0) continue;

            string key = "";
            if (rank == "owner") key = "4";
            else if (rank == "admin") key = "3";
            else if (rank == "mod") key = "2";
            else if (rank == "vip") key = "1";
            else if (rank == "jail") key = "j";
            if (key.Length == 0) continue;

            result[count] = key + ":" + name;
            count++;
        }
        string[] trimmed = new string[count];
        for (int i = 0; i < count; i++) trimmed[i] = result[i];
        return trimmed;
    }

    bool InFile(string key)
    {
        return StrIndex(assetEntries, key) >= 0 || StrIndex(urlEntries, key) >= 0;
    }

    public void ReloadRanks()
    {
        if (ranksUrl == null) return;
        string u = ranksUrl.Get();
        if (u == null || u.Length == 0) return;
        VRCStringDownloader.LoadUrl(ranksUrl, (IUdonEventReceiver)this);
    }

    public override void OnStringLoadSuccess(IVRCStringDownload result)
    {
        urlEntries = ParseRanks(result.Result);
        Debug.Log("[UdonAdminSystem] Loaded " + urlEntries.Length + " rank entries from URL");
        RefreshAdminUI();
        ApplyState();
        UpdateUI();
    }

    public override void OnStringLoadError(IVRCStringDownload result)
    {
        // keep whatever was loaded before
        Debug.LogWarning("[UdonAdminSystem] Rank file failed to load: " + result.ErrorCode + " " + result.Error);
        Notify("Rank file failed to load");
    }

    // ================= Tiers & permissions =================

    // Rank from the lists / instance owner / master only (ignores temporary promotions).
    int BaseTier(VRCPlayerApi p)
    {
        if (!Utilities.IsValid(p)) return 0;
        if (instanceOwnerIsAdmin && p.isInstanceOwner) return 3;
        if (masterIsAdmin && p.isMaster) return 3;
        return BaseTierName(p.displayName);
    }

    int BaseTierName(string displayName)
    {
        string n = displayName.ToLower();
        if (NameIn(ownerNames, n) || InFile("4:" + n)) return 4;
        if (NameIn(adminNames, n) || InFile("3:" + n)) return 3;
        if (NameIn(modNames, n) || InFile("2:" + n)) return 2;
        if (NameIn(vipNames, n) || InFile("1:" + n)) return 1;
        return 0;
    }

    // Temporary promotion / demotion for this instance, or -1 if there is none (or it has run out).
    int PromoValue(string name)
    {
        if (promoNames == null || promoTiers == null) return -1;
        int idx = StrIndex(promoNames, name);
        if (idx < 0 || idx >= promoTiers.Length) return -1;
        if (TimerExpired("p:" + name)) return -1;
        return promoTiers[idx];
    }

    // Effective rank: a temporary promotion / demotion wins over the lists.
    int GetTier(VRCPlayerApi p)
    {
        if (!Utilities.IsValid(p)) return 0;
        int ov = PromoValue(p.displayName);
        if (ov >= 0) return ov;
        return BaseTier(p);
    }

    // Hardcoded autoJailNames or "jail:" lines in the file. Anyone with a tier is exempt.
    bool IsAutoJailed(VRCPlayerApi p)
    {
        if (!Utilities.IsValid(p)) return false;
        if (GetTier(p) > 0) return false;
        string n = p.displayName.ToLower();
        return NameIn(autoJailNames, n) || InFile("j:" + n);
    }

    bool NameIn(string[] list, string lowerName)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] != null && list[i].Trim().ToLower() == lowerName) return true;
        }
        return false;
    }

    int MyTier() { return GetTier(Networking.LocalPlayer); }

    string MyName() { return Networking.LocalPlayer.displayName; }

    string TierName(int t)
    {
        if (t >= 4) return "OWNER";
        if (t == 3) return "ADMIN";
        if (t == 2) return "MOD";
        if (t == 1) return "VIP";
        return "none";
    }

    int TierFor(int perm)
    {
        switch (perm)
        {
            case P_GOTO: return tierGoto;
            case P_BRING: return tierBring;
            case P_SPAWN: return tierSpawn;
            case P_FREEZE: return tierFreeze;
            case P_MUTE: return tierMute;
            case P_JAIL: return tierJail;
            case P_SPEED: return Mathf.Min(tierSpeed, tierSelfEffects);
            case P_SIZE: return Mathf.Min(tierSize, tierSelfEffects);
            case P_ANNOUNCE: return tierAnnounce;
            case P_MESSAGE: return tierMessage;
            case P_TEXTBOX: return Mathf.Min(tierAnnounce, tierMessage);
            case P_ADMINROOM: return tierAdminRoom;
            case P_PICKUPS: return tierPickups;
            case P_CLEARALL: return tierClearAll;
            case P_LOG: return tierLog;
            case P_NOCLIP: return tierNoclip;
            case P_PROMOTE: return tierPromote;
            case P_JUMP: return Mathf.Min(tierJump, tierSelfEffects);
            case P_GRAV: return Mathf.Min(tierGrav, tierSelfEffects);
            case P_SPECTATE: return tierSpectate;
            case P_VIPROOM: return tierVipRoom;
            case P_TIMEOUT: return Mathf.Min(Mathf.Min(tierFreeze, tierMute), Mathf.Min(tierJail, tierPromote));
        }
        return 3;
    }

    bool Allow(int perm)
    {
        if (MyTier() >= TierFor(perm)) return true;
        Notify("You don't have permission for that");
        return false;
    }

    // Selected player, or null (with a message). hostile = you may only affect lower tiers, never yourself.
    VRCPlayerApi PickTarget(bool hostile)
    {
        VRCPlayerApi t = VRCPlayerApi.GetPlayerById(selectedId);
        if (!Utilities.IsValid(t))
        {
            Notify("Select a player first");
            return null;
        }
        if (hostile)
        {
            bool selfOk = debugAllowSelfTarget && t.isLocal;
            bool tierOk = debugIgnoreTierRule || GetTier(t) < MyTier();
            if (!selfOk && (t.isLocal || !tierOk))
            {
                Notify("You can't do that to " + t.displayName);
                return null;
            }
        }
        return t;
    }

    // Target for speed / size: yourself (tierSelfEffects) or a lower-tier player (tierSpeed / tierSize).
    VRCPlayerApi PickFxTarget(int perm)
    {
        VRCPlayerApi t = VRCPlayerApi.GetPlayerById(selectedId);
        if (!Utilities.IsValid(t))
        {
            Notify("Select a player first");
            return null;
        }
        int me = MyTier();
        if (t.isLocal)
        {
            if (me >= tierSelfEffects) return t;
            Notify("You don't have permission for that");
            return null;
        }
        int need = FxTierFor(perm);
        if (me < need || (!debugIgnoreTierRule && GetTier(t) >= me))
        {
            Notify("You can't do that to " + t.displayName);
            return null;
        }
        return t;
    }

    // For your own objects. They are hidden whenever you lack the rank (even if another script shows them
    // again), and shown again only at the moment you gain the rank, so a menu's own show/hide logic isn't
    // overridden the rest of the time.
    void ApplyRankObject(GameObject go, int need)
    {
        if (go == null) return;
        if (myTier < need) go.SetActive(false);
        else if (lastRankTier >= 0 && lastRankTier < need) go.SetActive(true);
    }

    void ApplyRankObjects(GameObject[] arr, int need)
    {
        if (arr == null) return;
        for (int i = 0; i < arr.Length; i++) ApplyRankObject(arr[i], need);
    }

    void RefreshAdminUI()
    {
        myTier = MyTier();
        if (adminPanels != null)
        {
            for (int i = 0; i < adminPanels.Length; i++)
            {
                if (adminPanels[i] != null) adminPanels[i].SetActive(myTier > 0);
            }
        }

        // losing your rank (a demotion, or a timed promotion running out) turns off staff-only modes
        if (noclipOn && myTier < tierNoclip) SetNoclip(false);
        if (spectating && myTier < tierSpectate) StopSpectate(true);

        string tag = "";
        if (noclipOn) tag += "   [NOCLIP ON]";
        if (spectating) tag += spectateCamMode ? "   [WATCHING]" : "   [SPECTATING: double-jump to exit]";
        SetTexts(tierLabels, "Your tier: " + TierName(myTier) + tag);
        if (gateObjects != null)
        {
            for (int i = 0; i < gateObjects.Length; i++)
            {
                if (gateObjects[i] == null) continue;
                if (gatePerms != null && i < gatePerms.Length)
                    gateObjects[i].SetActive(myTier >= TierFor(gatePerms[i])); // the panel's own buttons
                else
                    ApplyRankObject(gateObjects[i], 1); // an entry added without a permission: any ranked player
            }
        }
        ApplyRankObjects(visibleToVip, 1);
        ApplyRankObjects(visibleToMod, 2);
        ApplyRankObjects(visibleToAdmin, 3);
        ApplyRankObjects(visibleToOwner, 4);
        lastRankTier = myTier;
    }

    public override void OnMasterTransferred(VRCPlayerApi newMaster) { RefreshAdminUI(); }

    // ================= Selection =================

    VRCPlayerApi[] GetAll()
    {
        VRCPlayerApi[] all = new VRCPlayerApi[VRCPlayerApi.GetPlayerCount()];
        VRCPlayerApi.GetPlayers(all);
        return all;
    }

    public void SelectNext() { Cycle(1); }
    public void SelectPrev() { Cycle(-1); }

    public void SelectSelf()
    {
        if (MyTier() < 1) return;
        selectedId = Networking.LocalPlayer.playerId;
        UpdateUI();
    }

    void Cycle(int dir)
    {
        if (MyTier() < 1) return;
        VRCPlayerApi[] all = GetAll();
        int n = all.Length;
        if (n == 0) return;
        int cur = dir > 0 ? -1 : 0;
        for (int i = 0; i < n; i++)
        {
            if (Utilities.IsValid(all[i]) && all[i].playerId == selectedId) { cur = i; break; }
        }
        for (int step = 1; step <= n; step++)
        {
            int idx = (((cur + dir * step) % n) + n) % n;
            VRCPlayerApi p = all[idx];
            if (Utilities.IsValid(p) && !p.isLocal)
            {
                selectedId = p.playerId;
                UpdateUI();
                return;
            }
        }
        selectedId = -1;
        UpdateUI();
    }

    // ================= Player dropdown =================

    Color TierColor(int tier)
    {
        if (tier >= 4) return colorOwner;
        if (tier == 3) return colorAdmin;
        if (tier == 2) return colorMod;
        if (tier == 1) return colorVip;
        return colorNone;
    }

    void SetColors(Text[] arr, Color c)
    {
        if (arr == null) return;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null) arr[i].color = c;
        }
    }

    string RowLabel(VRCPlayerApi p)
    {
        string s = p.displayName;
        if (p.isLocal) s += " (you)";
        int t = GetTier(p);
        if (t > 0) s += "  [" + TierName(t) + "]";
        return s;
    }

    public void ToggleDropdown()
    {
        if (MyTier() < 1) return;
        SetDropdownOpen(!dropdownOpen);
    }

    void SetDropdownOpen(bool open)
    {
        dropdownOpen = open;
        SetActives(dropdownLists, open);
        if (open)
        {
            RefreshList();
            if (listScrolls != null)
            {
                for (int i = 0; i < listScrolls.Length; i++)
                {
                    if (listScrolls[i] != null) listScrolls[i].verticalNormalizedPosition = 1f;
                }
            }
        }
    }

    void RefreshList()
    {
        VRCPlayerApi[] all = GetAll();
        int[] ids = new int[all.Length];
        int n = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (Utilities.IsValid(all[i]))
            {
                ids[n] = all[i].playerId;
                n++;
            }
        }

        // sort by player id (= join order)
        for (int i = 1; i < n; i++)
        {
            int v = ids[i];
            int j = i - 1;
            while (j >= 0 && ids[j] > v)
            {
                ids[j + 1] = ids[j];
                j--;
            }
            ids[j + 1] = v;
        }

        listIds = new int[n];
        for (int i = 0; i < n; i++) listIds[i] = ids[i];

        if (rowTexts != null)
        {
            for (int i = 0; i < rowTexts.Length; i++)
            {
                int idx = i % LIST_ROWS;
                GameObject rowGO = (rowObjects != null && i < rowObjects.Length) ? rowObjects[i] : null;

                bool filled = false;
                if (idx < n && rowTexts[i] != null)
                {
                    VRCPlayerApi p = VRCPlayerApi.GetPlayerById(listIds[idx]);
                    if (Utilities.IsValid(p))
                    {
                        rowTexts[i].text = RowLabel(p);
                        rowTexts[i].color = TierColor(GetTier(p));
                        filled = true;
                    }
                }
                if (rowGO != null) rowGO.SetActive(filled);
            }
        }

        // size the scrolling area to the number of players
        if (listContents != null)
        {
            for (int i = 0; i < listContents.Length; i++)
            {
                if (listContents[i] != null) listContents[i].sizeDelta = new Vector2(0f, n * LIST_ROW_HEIGHT + 8f);
            }
        }
    }

    void PickRow(int r)
    {
        if (r < 0 || r >= listIds.Length) return;
        selectedId = listIds[r];
        SetDropdownOpen(false);
        UpdateUI();
    }

    public void PickRow0() { PickRow(0); }
    public void PickRow1() { PickRow(1); }
    public void PickRow2() { PickRow(2); }
    public void PickRow3() { PickRow(3); }
    public void PickRow4() { PickRow(4); }
    public void PickRow5() { PickRow(5); }
    public void PickRow6() { PickRow(6); }
    public void PickRow7() { PickRow(7); }
    public void PickRow8() { PickRow(8); }
    public void PickRow9() { PickRow(9); }
    public void PickRow10() { PickRow(10); }
    public void PickRow11() { PickRow(11); }
    public void PickRow12() { PickRow(12); }
    public void PickRow13() { PickRow(13); }
    public void PickRow14() { PickRow(14); }
    public void PickRow15() { PickRow(15); }
    public void PickRow16() { PickRow(16); }
    public void PickRow17() { PickRow(17); }
    public void PickRow18() { PickRow(18); }
    public void PickRow19() { PickRow(19); }
    public void PickRow20() { PickRow(20); }
    public void PickRow21() { PickRow(21); }
    public void PickRow22() { PickRow(22); }
    public void PickRow23() { PickRow(23); }
    public void PickRow24() { PickRow(24); }
    public void PickRow25() { PickRow(25); }
    public void PickRow26() { PickRow(26); }
    public void PickRow27() { PickRow(27); }
    public void PickRow28() { PickRow(28); }
    public void PickRow29() { PickRow(29); }
    public void PickRow30() { PickRow(30); }
    public void PickRow31() { PickRow(31); }
    public void PickRow32() { PickRow(32); }
    public void PickRow33() { PickRow(33); }
    public void PickRow34() { PickRow(34); }
    public void PickRow35() { PickRow(35); }
    public void PickRow36() { PickRow(36); }
    public void PickRow37() { PickRow(37); }
    public void PickRow38() { PickRow(38); }
    public void PickRow39() { PickRow(39); }

    // ================= Teleport =================

    public void GotoSelected()
    {
        if (!Allow(P_GOTO)) return;
        VRCPlayerApi t = PickTarget(false);
        if (!Utilities.IsValid(t) || t.isLocal) return;
        // land exactly on their position, facing the same way they are
        float yaw = t.GetRotation().eulerAngles.y;
        Networking.LocalPlayer.TeleportTo(t.GetPosition(), Quaternion.Euler(0f, yaw, 0f));
    }

    public void BringSelected()
    {
        if (!Allow(P_BRING)) return;
        VRCPlayerApi t = PickTarget(true);
        if (!Utilities.IsValid(t)) return;
        if (t.isLocal)
        {
            Notify("You can't bring yourself");
            return;
        }

        VRCPlayerApi lp = Networking.LocalPlayer;
        float yaw = lp.GetRotation().eulerAngles.y;

        TakeOwner();
        cmdType = CMD_BRING;
        cmdTarget = t.displayName;
        cmdPos = lp.GetPosition() + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * bringDistance;
        cmdYaw = yaw + 180f; // face the admin
        cmdSerial++;
        lastCmdSerial = cmdSerial;
        AddLog(MyName() + " brought " + t.displayName);
        Commit();
    }

    public void SpawnSelected()
    {
        if (!Allow(P_SPAWN)) return;
        VRCPlayerApi t = PickTarget(true);
        if (!Utilities.IsValid(t)) return;
        if (t.isLocal)
        {
            Notify("You can't send yourself to spawn");
            return;
        }

        TakeOwner();
        cmdType = CMD_SPAWN;
        cmdTarget = t.displayName;
        cmdSerial++;
        lastCmdSerial = cmdSerial;
        AddLog(MyName() + " sent " + t.displayName + " to spawn");
        Commit();
    }

    void HandleCommand()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        Dbg("HandleCommand: type=" + cmdType + " target=" + cmdTarget + " me=" + lp.displayName);
        if (cmdTarget != lp.displayName) return;
        if (cmdType == CMD_BRING) lp.TeleportTo(cmdPos, Quaternion.Euler(0f, cmdYaw, 0f));
        else if (cmdType == CMD_SPAWN) lp.Respawn();
        else if (cmdType == CMD_MESSAGE || cmdType == CMD_NOTICE) ShowAnnouncement(cmdText);
    }

    // Teleports YOU to the admin room (assign adminRoomPoint on this object).
    public void GotoAdminRoom()
    {
        if (!Allow(P_ADMINROOM)) return;
        if (adminRoomPoint == null)
        {
            Notify("Assign an Admin Room Point on the admin object first");
            return;
        }
        Networking.LocalPlayer.TeleportTo(adminRoomPoint.position, adminRoomPoint.rotation);
    }

    // ================= VIP room =================

    public int LocalTier() { return MyTier(); }

    // Frozen or jailed players can't use teleporters.
    public bool LocalIsRestricted() { return localFrozen || localJailed; }

    // Shows a banner in front of the local player (used by UdonAdminTeleporter for "access denied").
    public void ShowLocalBanner(string text) { ShowAnnouncement(text); }

    public void GotoVipRoom() { TryVipRoom(); }

    // Used by the panel button and by UdonAdminTeleporter doors. Players below tierVipRoom are turned away.
    public void TryVipRoom()
    {
        if (vipRoomPoint == null)
        {
            Notify("Assign a VIP Room Point on the admin object first");
            return;
        }
        if (MyTier() < tierVipRoom)
        {
            Notify("VIP access only");
            ShowAnnouncement("VIP access only");
            return;
        }
        Networking.LocalPlayer.TeleportTo(vipRoomPoint.position, vipRoomPoint.rotation);
    }

    // ================= Staff spawn =================

    bool UsesStaffSpawn()
    {
        return staffSpawnPoint != null && MyTier() >= tierStaffSpawn;
    }

    // Runs on the tick until it has moved the player once, or the join window has passed.
    // Waiting a moment lets VRChat finish placing you at the world spawn first, and covers
    // a ranks file that finishes downloading after you join.
    void TryStaffSpawn()
    {
        if (staffSpawnDone) return;
        float sinceJoin = Time.time - startTime;
        if (sinceJoin > staffSpawnWindow)
        {
            staffSpawnDone = true;
            return;
        }
        if (sinceJoin < 1f || !UsesStaffSpawn()) return;

        staffSpawnDone = true;
        Networking.LocalPlayer.TeleportTo(staffSpawnPoint.position, staffSpawnPoint.rotation);
    }

    // Respawning (menu, falling out of the world, or "To Spawn") also lands staff at their own spawn.
    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal) return;
        if (UsesStaffSpawn()) player.TeleportTo(staffSpawnPoint.position, staffSpawnPoint.rotation);
    }

    // ================= Freeze / Mute / Jail =================
    // Freeze, mute and jail can be timed: type minutes in the timeout box first (0 or empty = until cleared).
    // Jail also sends the jailed player a notice, including whatever is typed in the text box as the reason.

    public void ToggleFreeze()
    {
        if (!Allow(P_FREEZE)) return;
        VRCPlayerApi t = PickTarget(true);
        if (!Utilities.IsValid(t)) return;
        string n = t.displayName;
        TakeOwner();
        if (IsOn(frozenNames, "f:", n))
        {
            frozenNames = StrRemove(frozenNames, n);
            ClearTimer("f:" + n);
            AddLog(MyName() + " unfroze " + n);
        }
        else
        {
            int mins = Minutes();
            frozenNames = StrAdd(StrRemove(frozenNames, n), n);
            SetTimer("f:" + n, mins);
            string line = MyName() + " froze " + n;
            if (mins > 0) line += " for " + mins + " min";
            AddLog(line);
        }
        Commit();
    }

    public void ToggleMute()
    {
        if (!Allow(P_MUTE)) return;
        VRCPlayerApi t = PickTarget(true);
        if (!Utilities.IsValid(t)) return;
        string n = t.displayName;
        TakeOwner();
        if (IsOn(mutedNames, "m:", n))
        {
            mutedNames = StrRemove(mutedNames, n);
            ClearTimer("m:" + n);
            AddLog(MyName() + " unmuted " + n);
        }
        else
        {
            int mins = Minutes();
            mutedNames = StrAdd(StrRemove(mutedNames, n), n);
            SetTimer("m:" + n, mins);
            string line = MyName() + " muted " + n;
            if (mins > 0) line += " for " + mins + " min";
            AddLog(line);
        }
        Commit();
    }

    public void ToggleJail()
    {
        if (!Allow(P_JAIL)) return;
        if (jailPoint == null)
        {
            Notify("Assign a Jail Point on the admin object first");
            return;
        }
        VRCPlayerApi t = PickTarget(true);
        if (!Utilities.IsValid(t)) return;
        string n = t.displayName;
        if (IsAutoJailed(t))
        {
            Notify(n + " is on the auto-jail list");
            return;
        }
        TakeOwner();
        if (IsOn(jailedNames, "j:", n))
        {
            jailedNames = StrRemove(jailedNames, n);
            ClearTimer("j:" + n);
            AddLog(MyName() + " released " + n + " from jail");
        }
        else
        {
            int mins = Minutes(); // also syncs the text box, so inputValue is current below
            string reason = inputValue == null ? "" : inputValue.Trim();
            jailedNames = StrAdd(StrRemove(jailedNames, n), n);
            SetTimer("j:" + n, mins);

            string note = "You were jailed by " + MyName();
            if (mins > 0) note += " for " + mins + " min";
            if (reason.Length > 0) note += ":\n" + reason;
            SendNotice(n, note);
            if (reason.Length > 0) ClearInputs();

            string line = MyName() + " jailed " + n;
            if (mins > 0) line += " for " + mins + " min";
            if (reason.Length > 0) line += " (" + reason + ")";
            AddLog(line);
        }
        Commit();
    }

    public void ClearAllRestrictions()
    {
        if (!Allow(P_CLEARALL)) return;
        TakeOwner();
        frozenNames = new string[0];
        mutedNames = new string[0];
        jailedNames = new string[0];
        fxNames = new string[0];
        fxSpeed = new float[0];
        fxSize = new float[0];
        fxJump = new float[0];
        fxGrav = new float[0];
        // temporary rank changes ("p:" timers) are not restrictions, so they stay
        for (int i = timerKeys.Length - 1; i >= 0; i--)
        {
            if (!timerKeys[i].StartsWith("p:"))
            {
                timerKeys = StrRemoveAt(timerKeys, i);
                timerExp = DoubleRemoveAt(timerExp, i);
            }
        }
        AddLog(MyName() + " cleared all restrictions");
        Commit();
    }

    void SendToJail()
    {
        if (jailPoint == null) return;
        Networking.LocalPlayer.TeleportTo(jailPoint.position, jailPoint.rotation);
    }

    // ================= Speed / Size / Jump / Gravity =================

    int FxTierFor(int perm)
    {
        if (perm == P_SPEED) return tierSpeed;
        if (perm == P_SIZE) return tierSize;
        if (perm == P_JUMP) return tierJump;
        return tierGrav;
    }

    public void ApplySpeed() { SyncWidgets(); SetFxFor(P_SPEED, Mathf.Round(speedValue * 20f) / 20f); }
    public void ResetSpeed() { SetFxFor(P_SPEED, 1f); }
    public void ApplySize() { SyncWidgets(); SetFxFor(P_SIZE, Mathf.Round(sizeValue * 20f) / 20f); }
    public void ResetSize() { SetFxFor(P_SIZE, 0f); }
    public void ApplyJump() { SyncWidgets(); SetFxFor(P_JUMP, Mathf.Round(jumpValue * 10f) / 10f); }
    public void ResetJump() { SetFxFor(P_JUMP, -1f); }
    public void ApplyGrav() { SyncWidgets(); SetFxFor(P_GRAV, Mathf.Round(gravValue * 20f) / 20f); }
    public void ResetGrav() { SetFxFor(P_GRAV, -1f); }

    void SetFxFor(int perm, float v)
    {
        VRCPlayerApi t = PickFxTarget(perm);
        if (!Utilities.IsValid(t)) return;
        string n = t.displayName;
        TakeOwner();
        int idx = FxIndex(n, true);
        if (perm == P_SPEED)
        {
            fxSpeed[idx] = v;
            AddLog(MyName() + " set " + n + " speed to x" + v.ToString("0.00"));
        }
        else if (perm == P_SIZE)
        {
            fxSize[idx] = v;
            if (v > 0.01f) AddLog(MyName() + " set " + n + " size to " + v.ToString("0.00") + "m");
            else AddLog(MyName() + " reset " + n + " size");
        }
        else if (perm == P_JUMP)
        {
            fxJump[idx] = v;
            if (v >= 0f) AddLog(MyName() + " set " + n + " jump to " + v.ToString("0.0"));
            else AddLog(MyName() + " reset " + n + " jump");
        }
        else
        {
            fxGrav[idx] = v;
            if (v >= 0f) AddLog(MyName() + " set " + n + " gravity to x" + v.ToString("0.00"));
            else AddLog(MyName() + " reset " + n + " gravity");
        }
        PruneFx(n);
        Commit();
    }

    int FxIndex(string n, bool create)
    {
        int idx = StrIndex(fxNames, n);
        if (idx >= 0 || !create) return idx;
        fxNames = StrAdd(fxNames, n);
        fxSpeed = FloatAdd(fxSpeed, 1f);
        fxSize = FloatAdd(fxSize, 0f);
        fxJump = FloatAdd(fxJump, -1f);
        fxGrav = FloatAdd(fxGrav, -1f);
        return fxNames.Length - 1;
    }

    void PruneFx(string n)
    {
        int idx = StrIndex(fxNames, n);
        if (idx < 0) return;
        if (Mathf.Abs(fxSpeed[idx] - 1f) > 0.001f || fxSize[idx] > 0.01f || fxJump[idx] >= 0f || fxGrav[idx] >= 0f) return;
        fxNames = StrRemoveAt(fxNames, idx);
        fxSpeed = FloatRemoveAt(fxSpeed, idx);
        fxSize = FloatRemoveAt(fxSize, idx);
        fxJump = FloatRemoveAt(fxJump, idx);
        fxGrav = FloatRemoveAt(fxGrav, idx);
    }

    void ApplySpeedFx(VRCPlayerApi lp, float sp)
    {
        bool want = Mathf.Abs(sp - 1f) > 0.001f;
        if (want)
        {
            if (!speedForced)
            {
                baseWalk = lp.GetWalkSpeed();
                baseRun = lp.GetRunSpeed();
                baseStrafe = lp.GetStrafeSpeed();
                speedForced = true;
            }
            lp.SetWalkSpeed(baseWalk * sp);
            lp.SetRunSpeed(baseRun * sp);
            lp.SetStrafeSpeed(baseStrafe * sp);
        }
        else if (speedForced)
        {
            speedForced = false;
            lp.SetWalkSpeed(baseWalk);
            lp.SetRunSpeed(baseRun);
            lp.SetStrafeSpeed(baseStrafe);
        }
    }

    void ApplySizeFx(VRCPlayerApi lp, float sz)
    {
        if (sz > 0.01f)
        {
            bool first = !sizeForced;
            if (first)
            {
                savedEyeHeight = lp.GetAvatarEyeHeightAsMeters();
                lp.SetManualAvatarScalingAllowed(false);
                sizeForced = true;
            }
            if (first || Mathf.Abs(sz - appliedSize) > 0.001f)
            {
                appliedSize = sz;
                lp.SetAvatarEyeHeightByMeters(sz);
            }
        }
        else if (sizeForced)
        {
            sizeForced = false;
            lp.SetManualAvatarScalingAllowed(true);
            lp.SetAvatarEyeHeightByMeters(savedEyeHeight);
        }
    }

    void ApplyJumpFx(VRCPlayerApi lp, float jv)
    {
        if (jv >= 0f)
        {
            if (!jumpForced)
            {
                baseJump = lp.GetJumpImpulse();
                jumpForced = true;
            }
            lp.SetJumpImpulse(jv);
        }
        else if (jumpForced)
        {
            jumpForced = false;
            lp.SetJumpImpulse(baseJump);
        }
    }

    // Gravity is shared between the admin gravity effect and noclip (which needs it at 0).
    void ApplyGravity(VRCPlayerApi lp)
    {
        bool want = noclipOn || gravForcedValue >= 0f;
        if (want)
        {
            if (!gravForced)
            {
                baseGrav = lp.GetGravityStrength();
                gravForced = true;
            }
            lp.SetGravityStrength(noclipOn ? 0f : gravForcedValue);
        }
        else if (gravForced)
        {
            gravForced = false;
            lp.SetGravityStrength(baseGrav);
        }
    }

    // ================= Pickups =================

    public void ResetPickups()
    {
        if (!Allow(P_PICKUPS)) return;
        if (objectSyncs == null || objectSyncs.Length == 0)
        {
            Notify("No pickups assigned");
            return;
        }
        VRCPlayerApi lp = Networking.LocalPlayer;
        int count = 0;
        for (int i = 0; i < objectSyncs.Length; i++)
        {
            if (objectSyncs[i] == null) continue;
            Networking.SetOwner(lp, objectSyncs[i].gameObject);
            objectSyncs[i].Respawn();
            count++;
        }
        TakeOwner();
        AddLog(MyName() + " reset " + count + " pickups");
        Notify("Reset " + count + " pickups");
        Commit();
    }

    // ================= Timers & temporary ranks =================
    // Timed freeze / mute / jail / rank changes store their end time in timerKeys / timerExp
    // ("f:name", "m:name", "j:name", "p:name") using VRChat's server clock, so every client agrees.
    // A timer that has run out simply makes the entry inactive; nothing has to remove it.

    int ParseMinutes(string str)
    {
        if (str == null) return 0;
        int v = 0;
        for (int i = 0; i < str.Length; i++)
        {
            int d = "0123456789".IndexOf(str[i]);
            if (d >= 0)
            {
                v = v * 10 + d;
                if (v > 10080) return 10080; // cap at one week
            }
        }
        return v;
    }

    // Minutes typed in the timeout box (0 = no timeout).
    int Minutes()
    {
        SyncWidgets();
        return ParseMinutes(minutesText);
    }

    double ServerNow() { return Networking.GetServerTimeInSeconds(); }

    bool TimerExpired(string key)
    {
        int i = StrIndex(timerKeys, key);
        if (i < 0 || i >= timerExp.Length) return false;
        return ServerNow() >= timerExp[i];
    }

    // Seconds left on a timer, or -1 if the entry has no timer.
    double TimerRemaining(string key)
    {
        int i = StrIndex(timerKeys, key);
        if (i < 0 || i >= timerExp.Length) return -1.0;
        return timerExp[i] - ServerNow();
    }

    void ClearTimer(string key)
    {
        int i = StrIndex(timerKeys, key);
        if (i < 0) return;
        timerKeys = StrRemoveAt(timerKeys, i);
        if (i < timerExp.Length) timerExp = DoubleRemoveAt(timerExp, i);
    }

    void SetTimer(string key, int minutes)
    {
        ClearTimer(key);
        if (minutes <= 0) return;
        timerKeys = StrAdd(timerKeys, key);
        timerExp = DoubleAdd(timerExp, ServerNow() + minutes * 60.0);
    }

    // True if the name is in the list and its timer (if it has one) hasn't run out.
    bool IsOn(string[] list, string prefix, string name)
    {
        if (StrIndex(list, name) < 0) return false;
        return !TimerExpired(prefix + name);
    }

    string Remaining(string key)
    {
        double r = TimerRemaining(key);
        if (r < 0.0) return "";
        if (r < 60.0) return " <1m";
        return " " + ((int)(r / 60.0) + 1) + "m";
    }

    int ActiveTimerCount()
    {
        int c = 0;
        double now = ServerNow();
        for (int i = 0; i < timerExp.Length; i++)
        {
            if (now < timerExp[i]) c++;
        }
        return c;
    }

    // Private notice shown as a banner on one player's screen (jail reason, rank change).
    void SendNotice(string targetName, string text)
    {
        cmdType = CMD_NOTICE;
        cmdTarget = targetName;
        cmdText = text;
        cmdSerial++;
        lastCmdSerial = cmdSerial;
    }

    // ================= Promote / Demote =================
    // Changes someone's rank by one step for the rest of the instance (or N minutes from the timeout box).
    // You can only change players below your own rank, and never grant a rank above your own.

    public void PromoteSelected() { ChangeRank(1); }
    public void DemoteSelected() { ChangeRank(-1); }

    void ChangeRank(int delta)
    {
        if (!Allow(P_PROMOTE)) return;
        VRCPlayerApi t = PickTarget(true);
        if (!Utilities.IsValid(t)) return;

        if (t.isLocal)
        {
            Notify("You can't change your own rank");
            return;
        }

        int me = MyTier();
        int cur = GetTier(t);
        int maxGrant = Mathf.Max(0, me - 1); // you can only ever grant a rank one below your own
        int target = Mathf.Clamp(cur + delta, 0, maxGrant);
        if (target == cur)
        {
            Notify(delta > 0 ? "You can only promote up to one rank below your own" : "Already at the lowest rank");
            return;
        }

        string n = t.displayName;
        int baseTier = BaseTier(t);
        int mins = Minutes();
        bool timed = mins > 0 && target != baseTier;

        TakeOwner();
        int idx = StrIndex(promoNames, n);
        if (idx >= 0)
        {
            promoNames = StrRemoveAt(promoNames, idx);
            promoTiers = IntRemoveAt(promoTiers, idx);
        }
        ClearTimer("p:" + n);
        if (target != baseTier) // returning to their normal rank just removes the override
        {
            promoNames = StrAdd(promoNames, n);
            promoTiers = IntAdd(promoTiers, target);
            SetTimer("p:" + n, mins);
        }

        string verb = delta > 0 ? "promoted" : "demoted";
        string line = MyName() + " " + verb + " " + n + " to " + TierName(target);
        if (timed) line += " for " + mins + " min";
        AddLog(line);

        string note = "You were " + verb + " to " + TierName(target) + " by " + MyName();
        if (timed) note += " for " + mins + " min";
        SendNotice(n, note);
        Commit();
    }

    // ================= Noclip (colliders off, this player only) =================

    public void ToggleNoclip()
    {
        if (!Allow(P_NOCLIP)) return;
        if (!noclipOn && (noclipRoots == null || noclipRoots.Length == 0))
        {
            Notify("Assign Noclip Roots (your world geometry) first");
            return;
        }
        SetNoclip(!noclipOn);
    }

    void GatherColliders()
    {
        noclipCols = new Collider[0];
        if (noclipRoots == null) return;
        for (int r = 0; r < noclipRoots.Length; r++)
        {
            if (noclipRoots[r] == null) continue;
            Collider[] found = noclipRoots[r].GetComponentsInChildren<Collider>(true);
            Collider[] merged = new Collider[noclipCols.Length + found.Length];
            for (int i = 0; i < noclipCols.Length; i++) merged[i] = noclipCols[i];
            for (int i = 0; i < found.Length; i++) merged[noclipCols.Length + i] = found[i];
            noclipCols = merged;
        }
    }

    void SetNoclip(bool on)
    {
        if (on == noclipOn) return;
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (on)
        {
            GatherColliders();
            noclipWasOn = new bool[noclipCols.Length];
            for (int i = 0; i < noclipCols.Length; i++)
            {
                Collider c = noclipCols[i];
                // triggers are left alone (teleporters, zones); only solid colliders are switched off
                if (c != null && c.enabled && !c.isTrigger)
                {
                    noclipWasOn[i] = true;
                    c.enabled = false;
                }
            }
            noclipStartPos = lp.GetPosition();
            noclipStartRot = lp.GetRotation();
            noclipOn = true;
        }
        else
        {
            for (int i = 0; i < noclipCols.Length; i++)
            {
                if (noclipWasOn[i] && noclipCols[i] != null) noclipCols[i].enabled = true;
            }
            noclipOn = false;
            if (noclipReturnOnExit) lp.TeleportTo(noclipStartPos, noclipStartRot);
        }
        ApplyGravity(lp);
        RefreshAdminUI();
    }

    // Per frame while noclipping: gravity is 0, so this only sets the vertical speed from your input.
    void NoclipTick()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        float up = 0f;
        if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space)) up += 1f;
        if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftControl)) up -= 1f;
        up += Input.GetAxis("Oculus_CrossPlatform_SecondaryThumbstickVertical");
        Vector3 v = lp.GetVelocity();
        v.y = Mathf.Clamp(up, -1f, 1f) * noclipVerticalSpeed;
        lp.SetVelocity(v);
    }

    // ================= Spectate =================

    public void ToggleSpectate()
    {
        if (!Allow(P_SPECTATE)) return;
        if (spectating)
        {
            StopSpectate(true);
            return;
        }
        VRCPlayerApi t = PickTarget(false);
        if (!Utilities.IsValid(t)) return;
        if (t.isLocal)
        {
            Notify("Select another player to spectate");
            return;
        }

        spectateId = t.playerId;
        spectateCamMode = spectateWithCamera && spectateCamera != null;
        spectating = true;

        if (spectateCamMode)
        {
            // camera mode: you stay where you are and their view appears on the panel
            lastCamTitleId = -1;
            spectateCamera.enabled = true;
            SetActives(spectateViews, true);
            SetActives(spectateHints, false);
        }
        else
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            spectateReturnPos = lp.GetPosition();
            spectateReturnRot = lp.GetRotation();
            lp.Immobilize(true);
        }
        RefreshAdminUI();
    }

    void StopSpectate(bool goBack)
    {
        if (!spectating) return;
        spectating = false;

        if (spectateCamMode)
        {
            spectateCamMode = false;
            if (spectateCamera != null) spectateCamera.enabled = false;
            SetActives(spectateViews, false);
            SetActives(spectateHints, true);
            SetTexts(spectateTitles, "SPECTATE CAM");
            lastCamTitleId = -1;
        }
        else
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            lp.Immobilize(localFrozen); // stay frozen if an admin froze you meanwhile
            if (goBack) lp.TeleportTo(spectateReturnPos, spectateReturnRot);
        }
        RefreshAdminUI();
    }

    // Camera mode, per frame: put the camera at the watched player's eyes. Picking another player in the
    // dropdown switches the view to them.
    void SpectateCamTick()
    {
        if (selectedId != spectateId)
        {
            VRCPlayerApi sel = VRCPlayerApi.GetPlayerById(selectedId);
            if (Utilities.IsValid(sel) && !sel.isLocal) spectateId = selectedId;
        }

        VRCPlayerApi t = VRCPlayerApi.GetPlayerById(spectateId);
        if (!Utilities.IsValid(t) || spectateCamera == null)
        {
            StopSpectate(false);
            Notify("The watched player left");
            return;
        }

        if (spectateId != lastCamTitleId)
        {
            lastCamTitleId = spectateId;
            SetTexts(spectateTitles, "WATCHING: " + t.displayName);
        }

        VRCPlayerApi.TrackingData head = t.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        // a little in front of the eyes so their own head isn't in the shot
        spectateCamera.transform.SetPositionAndRotation(head.position + head.rotation * Vector3.forward * 0.1f, head.rotation);
    }

    // Per frame while spectating: stand where the spectated player stands, facing the way they face.
    void SpectateTick()
    {
        VRCPlayerApi t = VRCPlayerApi.GetPlayerById(spectateId);
        if (!Utilities.IsValid(t))
        {
            StopSpectate(true);
            Notify("The spectated player left");
            return;
        }
        VRCPlayerApi lp = Networking.LocalPlayer;
        float yaw = t.GetRotation().eulerAngles.y;
        Quaternion face = Quaternion.Euler(0f, yaw, 0f);
        Vector3 pos = t.GetPosition() + face * Vector3.back * spectateDistance;
        // keep your own facing so you can look around, unless spectateMatchFacing locks it to theirs
        lp.TeleportTo(pos, spectateMatchFacing ? face : lp.GetRotation());
    }

    // Double-tap jump while spectating to leave (works with the camera locked and no panel in reach).
    public override void InputJump(bool value, UdonInputEventArgs args)
    {
        if (value) JumpPressed();
    }

    void JumpPressed()
    {
        if (!spectating || spectateCamMode) return; // camera mode doesn't lock you, so normal jumping must not exit it
        int f = Time.frameCount;
        if (f == lastJumpFrame) return; // the key and the input event can both report the same press
        lastJumpFrame = f;

        float now = Time.time;
        if (now - lastJumpTime < 0.4f)
        {
            lastJumpTime = -10f;
            StopSpectate(true);
        }
        else
        {
            lastJumpTime = now;
        }
    }

    // ================= Confirm step for destructive buttons =================

    public void AskClearAll()
    {
        if (!Allow(P_CLEARALL)) return;
        Ask(ACT_CLEARALL, "Clear everything?");
    }

    public void AskResetPickups()
    {
        if (!Allow(P_PICKUPS)) return;
        Ask(ACT_PICKUPS, "Reset all pickups?");
    }

    void Ask(int action, string text)
    {
        if (!confirmDestructive)
        {
            RunAction(action);
            return;
        }
        pendingAction = action;
        pendingTimer = 8f;
        SetTexts(confirmLabels, text);
        SetActives(confirmGroups, true);
    }

    public void ConfirmPending()
    {
        int a = pendingAction;
        CancelPending();
        RunAction(a);
    }

    public void CancelPending()
    {
        pendingAction = 0;
        pendingTimer = 0f;
        SetActives(confirmGroups, false);
    }

    void RunAction(int a)
    {
        if (a == ACT_CLEARALL) ClearAllRestrictions();
        else if (a == ACT_PICKUPS) ResetPickups();
    }

    // ================= Announcements =================

    public void SendAnnouncement()
    {
        if (!Allow(P_ANNOUNCE)) return;
        SyncWidgets();
        string msg = inputValue;
        if (msg == null) return;
        msg = msg.Trim();
        if (msg.Length == 0)
        {
            Notify("Type a message first");
            return;
        }
        TakeOwner();
        announceText = msg;
        announceSerial++;
        lastAnnounceSerial = announceSerial;
        ShowAnnouncement(msg);
        ClearInputs();
        AddLog(MyName() + " announced: " + msg);
        Commit();
    }

    // Sends the text box contents to ONLY the selected player (shown as a banner on their screen).
    public void MessageSelected()
    {
        if (!Allow(P_MESSAGE)) return;
        VRCPlayerApi t = PickTarget(false);
        if (!Utilities.IsValid(t)) return;

        SyncWidgets();
        string msg = inputValue;
        if (msg == null) return;
        msg = msg.Trim();
        if (msg.Length == 0)
        {
            Notify("Type a message first");
            return;
        }

        string text = "Message from " + MyName() + ":\n" + msg;
        TakeOwner();
        if (t.isLocal)
        {
            ShowAnnouncement(text); // messaging yourself: just show it locally
        }
        else
        {
            cmdType = CMD_MESSAGE;
            cmdTarget = t.displayName;
            cmdText = text;
            cmdSerial++;
            lastCmdSerial = cmdSerial;
        }
        ClearInputs();
        AddLog(MyName() + " messaged " + t.displayName + ": " + msg);
        Commit();
    }

    void ShowAnnouncement(string msg)
    {
        Dbg("ShowAnnouncement: canvasAssigned=" + (announceCanvas != null) + " textAssigned=" + (announceBannerText != null) + " msg=" + msg);
        if (announceCanvas == null) return;
        if (announceBannerText != null) announceBannerText.text = msg;
        announceTimer = announceSeconds;
        announceCanvas.SetActive(true);
        FollowHead();
        Dbg("ShowAnnouncement: activeInHierarchy=" + announceCanvas.activeInHierarchy + " pos=" + announceCanvas.transform.position);
    }

    void FollowHead()
    {
        if (announceCanvas == null) return;
        VRCPlayerApi.TrackingData head = Networking.LocalPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        announceCanvas.transform.position = head.position + head.rotation * (Vector3.forward * bannerDistance + Vector3.up * bannerHeight);
        announceCanvas.transform.rotation = head.rotation;
    }

    // ================= Action log =================

    void AddLog(string msg)
    {
        string line = "[" + System.DateTime.Now.ToString("HH:mm:ss") + "] " + msg;
        if (logText == null || logText.Length == 0) logText = line;
        else logText = logText + "\n" + line;
        logText = LastLines(logText, maxLogLines);
    }

    string LastLines(string s, int n)
    {
        if (s == null) return "";
        int count = 0;
        for (int i = s.Length - 1; i >= 0; i--)
        {
            if (s[i] == '\n')
            {
                count++;
                if (count == n) return s.Substring(i + 1);
            }
        }
        return s;
    }

    // ================= Security: receiver-side verification =================
    // Every player's client runs this script, so a modified client can write ANY synced value or claim any
    // tier. Receivers therefore never trust an incoming change. For each field that changed they check, using
    // their OWN copy of the tier lists, that the object's owner (the player who made the change, as reported
    // by VRChat) has a high enough tier, and revert the change if not. A modified client can still ignore
    // restrictions on its own machine, but it can no longer affect anyone else through this script.

    string[] accFrozen = new string[0];
    string[] accMuted = new string[0];
    string[] accJailed = new string[0];
    string[] accFxNames = new string[0];
    float[] accFxSpeed = new float[0];
    float[] accFxSize = new float[0];
    float[] accFxJump = new float[0];
    float[] accFxGrav = new float[0];
    string[] accTimerKeys = new string[0];
    double[] accTimerExp = new double[0];
    string[] accPromoNames = new string[0];
    int[] accPromoTiers = new int[0];
    int accCmdSerial;
    int accCmdType;
    string accCmdTarget = "";
    string accCmdText = "";
    Vector3 accCmdPos;
    float accCmdYaw;
    int accAnnounceSerial;
    string accAnnounceText = "";

    string[] CopyStr(string[] a)
    {
        if (a == null) return new string[0];
        string[] r = new string[a.Length];
        for (int i = 0; i < a.Length; i++) r[i] = a[i];
        return r;
    }

    float[] CopyFloat(float[] a)
    {
        if (a == null) return new float[0];
        float[] r = new float[a.Length];
        for (int i = 0; i < a.Length; i++) r[i] = a[i];
        return r;
    }

    bool SameStr(string[] a, string[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    bool SameInt(int[] a, int[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    void AcceptAll()
    {
        accFrozen = CopyStr(frozenNames);
        accMuted = CopyStr(mutedNames);
        accJailed = CopyStr(jailedNames);
        AcceptFx();
        AcceptTimers();
        AcceptPromos();
        AcceptCmd();
        accAnnounceSerial = announceSerial;
        accAnnounceText = announceText;
    }

    void AcceptFx()
    {
        accFxNames = CopyStr(fxNames);
        accFxSpeed = CopyFloat(fxSpeed);
        accFxSize = CopyFloat(fxSize);
        accFxJump = CopyFloat(fxJump);
        accFxGrav = CopyFloat(fxGrav);
    }

    void AcceptTimers()
    {
        accTimerKeys = CopyStr(timerKeys);
        accTimerExp = new double[timerExp.Length];
        for (int i = 0; i < timerExp.Length; i++) accTimerExp[i] = timerExp[i];
    }

    void RevertTimers()
    {
        timerKeys = CopyStr(accTimerKeys);
        timerExp = new double[accTimerExp.Length];
        for (int i = 0; i < accTimerExp.Length; i++) timerExp[i] = accTimerExp[i];
    }

    void AcceptPromos()
    {
        accPromoNames = CopyStr(promoNames);
        accPromoTiers = new int[promoTiers.Length];
        for (int i = 0; i < promoTiers.Length; i++) accPromoTiers[i] = promoTiers[i];
    }

    void RevertPromos()
    {
        promoNames = CopyStr(accPromoNames);
        promoTiers = new int[accPromoTiers.Length];
        for (int i = 0; i < accPromoTiers.Length; i++) promoTiers[i] = accPromoTiers[i];
    }

    void AcceptCmd()
    {
        accCmdSerial = cmdSerial;
        accCmdType = cmdType;
        accCmdTarget = cmdTarget;
        accCmdText = cmdText;
        accCmdPos = cmdPos;
        accCmdYaw = cmdYaw;
    }

    void RevertFx()
    {
        fxNames = CopyStr(accFxNames);
        fxSpeed = CopyFloat(accFxSpeed);
        fxSize = CopyFloat(accFxSize);
        fxJump = CopyFloat(accFxJump);
        fxGrav = CopyFloat(accFxGrav);
    }

    void RevertCmd()
    {
        cmdSerial = accCmdSerial;
        cmdType = accCmdType;
        cmdTarget = accCmdTarget;
        cmdText = accCmdText;
        cmdPos = accCmdPos;
        cmdYaw = accCmdYaw;
    }

    void RevertAll()
    {
        frozenNames = CopyStr(accFrozen);
        mutedNames = CopyStr(accMuted);
        jailedNames = CopyStr(accJailed);
        RevertFx();
        RevertTimers();
        RevertPromos();
        RevertCmd();
        announceSerial = accAnnounceSerial;
        announceText = accAnnounceText;
    }

    void Reject(string what, string ownerName)
    {
        Debug.LogWarning("[UdonAdminSystem] Blocked unauthorised change to " + what + " from " + ownerName);
        Notify("Blocked unauthorised " + what + " change from " + ownerName);
    }

    // Tier of a display name: the live player if they're here, otherwise whatever the lists say.
    int TierOfDisplayName(string displayName)
    {
        VRCPlayerApi[] all = GetAll();
        for (int i = 0; i < all.Length; i++)
        {
            if (Utilities.IsValid(all[i]) && all[i].displayName == displayName) return GetTier(all[i]);
        }
        int ov = PromoValue(displayName);
        if (ov >= 0) return ov;
        return BaseTierName(displayName);
    }

    // Names newly added to a list must be players the owner is allowed to restrict (lower tier, not themselves).
    bool AddedNamesAllowed(string[] now, string[] before, int ownerTier, string ownerName)
    {
        if (debugIgnoreTierRule) return true;
        for (int i = 0; i < now.Length; i++)
        {
            string n = now[i];
            if (StrIndex(before, n) >= 0) continue;
            if (n == ownerName)
            {
                if (debugAllowSelfTarget) continue;
                return false;
            }
            if (TierOfDisplayName(n) >= ownerTier) return false;
        }
        return true;
    }

    float FxValue(string[] names, float[] values, string name, float fallback)
    {
        int idx = StrIndex(names, name);
        if (idx >= 0 && idx < values.Length) return values[idx];
        return fallback;
    }

    // Tier needed to make whatever speed / size / jump / gravity changes are present (0 = no change).
    int FxNameNeed(string name, string ownerName)
    {
        bool speedChanged = Mathf.Abs(FxValue(fxNames, fxSpeed, name, 1f) - FxValue(accFxNames, accFxSpeed, name, 1f)) > 0.001f;
        bool sizeChanged = Mathf.Abs(FxValue(fxNames, fxSize, name, 0f) - FxValue(accFxNames, accFxSize, name, 0f)) > 0.001f;
        bool jumpChanged = Mathf.Abs(FxValue(fxNames, fxJump, name, -1f) - FxValue(accFxNames, accFxJump, name, -1f)) > 0.001f;
        bool gravChanged = Mathf.Abs(FxValue(fxNames, fxGrav, name, -1f) - FxValue(accFxNames, accFxGrav, name, -1f)) > 0.001f;
        if (!speedChanged && !sizeChanged && !jumpChanged && !gravChanged) return 0;
        if (name == ownerName) return tierSelfEffects;
        int need = 0;
        if (speedChanged) need = Mathf.Max(need, tierSpeed);
        if (sizeChanged) need = Mathf.Max(need, tierSize);
        if (jumpChanged) need = Mathf.Max(need, tierJump);
        if (gravChanged) need = Mathf.Max(need, tierGrav);
        return need;
    }

    int FxNeededTier(string ownerName)
    {
        int need = 0;
        for (int i = 0; i < fxNames.Length; i++) need = Mathf.Max(need, FxNameNeed(fxNames[i], ownerName));
        for (int i = 0; i < accFxNames.Length; i++) need = Mathf.Max(need, FxNameNeed(accFxNames[i], ownerName));
        return need;
    }

    int TimerKeyNeed(string key)
    {
        if (key.StartsWith("f:")) return tierFreeze;
        if (key.StartsWith("m:")) return tierMute;
        if (key.StartsWith("j:")) return tierJail;
        return tierPromote;
    }

    // Highest tier needed to explain the differences between the incoming timers and the accepted ones.
    int TimersNeededTier()
    {
        int need = 0;
        for (int i = 0; i < timerKeys.Length; i++)
        {
            int ai = StrIndex(accTimerKeys, timerKeys[i]);
            bool same = ai >= 0 && ai < accTimerExp.Length && i < timerExp.Length
                && Mathf.Abs((float)(timerExp[i] - accTimerExp[ai])) < 0.5f;
            if (!same) need = Mathf.Max(need, TimerKeyNeed(timerKeys[i]));
        }
        for (int i = 0; i < accTimerKeys.Length; i++)
        {
            if (StrIndex(timerKeys, accTimerKeys[i]) < 0) need = Mathf.Max(need, TimerKeyNeed(accTimerKeys[i]));
        }
        return need;
    }

    int PromoIn(string[] names, int[] tiers, string name)
    {
        int idx = StrIndex(names, name);
        if (idx >= 0 && idx < tiers.Length) return tiers[idx];
        return -1;
    }

    // A rank change is only valid if the owner may change that player (lower rank, not themselves)
    // and isn't granting a rank above their own.
    bool PromoChangeAllowed(int ownerTier, string ownerName)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            string[] names = pass == 0 ? promoNames : accPromoNames;
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i];
                int nv = PromoIn(promoNames, promoTiers, n);
                int ov = PromoIn(accPromoNames, accPromoTiers, n);
                if (nv == ov) continue;
                if (n == ownerName) return false; // nobody changes their own rank
                if (debugIgnoreTierRule) continue;
                int before = ov >= 0 ? ov : BaseTierName(n);
                if (before >= ownerTier) return false;   // can't change peers or superiors
                int after = nv >= 0 ? nv : BaseTierName(n);
                if (after >= ownerTier) return false;    // only ever one rank below your own
            }
        }
        return true;
    }

    void VerifyIncoming(bool initialSync)
    {
        if (!verifySenders)
        {
            AcceptAll();
            return;
        }

        VRCPlayerApi owner = Networking.GetOwner(gameObject);
        bool ownerValid = Utilities.IsValid(owner);
        int ot = ownerValid ? GetTier(owner) : 0;
        string on = ownerValid ? owner.displayName : "";

        // The instance's existing state, received when joining.
        if (initialSync)
        {
            if (!strictInitialSync || ot >= 1) AcceptAll();
            else RevertAll();
            return;
        }

        // freeze / mute / jail lists
        if (!SameStr(frozenNames, accFrozen))
        {
            if (ot >= tierFreeze && AddedNamesAllowed(frozenNames, accFrozen, ot, on)) accFrozen = CopyStr(frozenNames);
            else
            {
                frozenNames = CopyStr(accFrozen);
                Reject("freeze list", on);
            }
        }
        if (!SameStr(mutedNames, accMuted))
        {
            if (ot >= tierMute && AddedNamesAllowed(mutedNames, accMuted, ot, on)) accMuted = CopyStr(mutedNames);
            else
            {
                mutedNames = CopyStr(accMuted);
                Reject("mute list", on);
            }
        }
        if (!SameStr(jailedNames, accJailed))
        {
            if (ot >= tierJail && AddedNamesAllowed(jailedNames, accJailed, ot, on)) accJailed = CopyStr(jailedNames);
            else
            {
                jailedNames = CopyStr(accJailed);
                Reject("jail list", on);
            }
        }

        // timeouts on freeze / mute / jail / rank changes
        int timerNeed = TimersNeededTier();
        if (timerNeed == 0 || ot >= timerNeed) AcceptTimers();
        else
        {
            RevertTimers();
            Reject("timeout", on);
        }

        // temporary promotions / demotions
        if (!SameStr(promoNames, accPromoNames) || !SameInt(promoTiers, accPromoTiers))
        {
            if (ot >= tierPromote && PromoChangeAllowed(ot, on)) AcceptPromos();
            else
            {
                RevertPromos();
                Reject("rank change", on);
            }
        }

        // speed / size / jump / gravity
        int fxNeed = FxNeededTier(on);
        if (fxNeed == 0) AcceptFx();
        else if (ot >= fxNeed) AcceptFx();
        else
        {
            RevertFx();
            Reject("speed/size", on);
        }

        // one-shot commands (bring / to spawn / private message)
        if (cmdSerial != accCmdSerial)
        {
            int need = tierMessage;
            if (cmdType == CMD_BRING) need = tierBring;
            else if (cmdType == CMD_SPAWN) need = tierSpawn;
            else if (cmdType == CMD_NOTICE) need = Mathf.Min(Mathf.Min(tierFreeze, tierMute), Mathf.Min(tierJail, tierPromote));

            bool ok = ot >= need;
            if (ok && cmdType != CMD_MESSAGE && !debugIgnoreTierRule && TierOfDisplayName(cmdTarget) >= ot) ok = false;

            if (ok) AcceptCmd();
            else
            {
                RevertCmd();
                Reject("command", on);
            }
        }

        // world announcements
        if (announceSerial != accAnnounceSerial)
        {
            if (ot >= tierAnnounce)
            {
                accAnnounceSerial = announceSerial;
                accAnnounceText = announceText;
            }
            else
            {
                announceSerial = accAnnounceSerial;
                announceText = accAnnounceText;
                Reject("announcement", on);
            }
        }
        // The action log is cosmetic and always accepted (so it can be forged; see notes).
    }

    // ================= Sync =================

    void TakeOwner()
    {
        if (!Networking.IsOwner(gameObject))
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
    }

    void Dbg(string m)
    {
        if (debugLog) Debug.Log("[UdonAdminSystem] " + m);
    }

    void Commit()
    {
        EnsureState();
        Dbg("Commit: isOwner=" + Networking.IsOwner(gameObject) + " owner=" + Networking.GetOwner(gameObject).displayName
            + " cmdSerial=" + cmdSerial + " frozen=" + frozenNames.Length + " muted=" + mutedNames.Length + " jailed=" + jailedNames.Length);
        AcceptAll(); // what I send is, by definition, what I accept
        RequestSerialization();
        ApplyState();
        UpdateUI();
    }

    public override void OnDeserialization()
    {
        // The first sync after joining is the instance's existing state: don't replay old commands from it.
        bool initialSync = !gotFirstSync && (Time.time - startTime) < 10f;
        gotFirstSync = true;
        EnsureState();
        Dbg("OnDeserialization: initialSync=" + initialSync + " cmdSerial=" + cmdSerial + " lastCmdSerial=" + lastCmdSerial + " announceSerial=" + announceSerial + " lastAnnounceSerial=" + lastAnnounceSerial
            + " frozen=" + frozenNames.Length + " muted=" + mutedNames.Length + " jailed=" + jailedNames.Length);

        VerifyIncoming(initialSync);

        if (initialSync)
        {
            lastCmdSerial = cmdSerial;
            lastAnnounceSerial = announceSerial;
        }
        else
        {
            if (cmdSerial != lastCmdSerial)
            {
                lastCmdSerial = cmdSerial;
                HandleCommand();
            }
            if (announceSerial != lastAnnounceSerial)
            {
                lastAnnounceSerial = announceSerial;
                ShowAnnouncement(announceText);
            }
        }
        ApplyState();
        UpdateUI();
    }

    void EnsureState()
    {
        if (frozenNames == null) frozenNames = new string[0];
        if (mutedNames == null) mutedNames = new string[0];
        if (jailedNames == null) jailedNames = new string[0];
        if (fxNames == null) fxNames = new string[0];
        if (fxSpeed == null) fxSpeed = new float[0];
        if (fxSize == null) fxSize = new float[0];
        if (fxJump == null) fxJump = new float[0];
        if (fxGrav == null) fxGrav = new float[0];
        if (timerKeys == null) timerKeys = new string[0];
        if (timerExp == null) timerExp = new double[0];
        if (promoNames == null) promoNames = new string[0];
        if (promoTiers == null) promoTiers = new int[0];
        if (logText == null) logText = "";
        if (cmdTarget == null) cmdTarget = "";
        if (cmdText == null) cmdText = "";
        if (announceText == null) announceText = "";
    }

    void ApplyState()
    {
        EnsureState();
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (!Utilities.IsValid(lp)) return;
        string me = lp.displayName;

        // freeze (while spectating you stay immobilised either way; StopSpectate restores the frozen state)
        bool f = IsOn(frozenNames, "f:", me);
        if (f != localFrozen)
        {
            localFrozen = f;
            if (!spectating) lp.Immobilize(f);
        }

        // jail
        bool j = IsOn(jailedNames, "j:", me) || IsAutoJailed(lp);
        if (j && !localJailed)
        {
            localJailed = true;
            SendToJail();
        }
        else if (!j && localJailed)
        {
            localJailed = false;
            if (releaseToSpawn) lp.Respawn();
        }

        // speed / size / jump / gravity
        float sp = 1f;
        float sz = 0f;
        float jv = -1f;
        float gv = -1f;
        int fi = StrIndex(fxNames, me);
        if (fi >= 0 && fi < fxSpeed.Length && fi < fxSize.Length && fi < fxJump.Length && fi < fxGrav.Length)
        {
            sp = fxSpeed[fi];
            sz = fxSize[fi];
            jv = fxJump[fi];
            gv = fxGrav[fi];
        }
        ApplySpeedFx(lp, sp);
        ApplySizeFx(lp, sz);
        ApplyJumpFx(lp, jv);
        gravForcedValue = gv;
        ApplyGravity(lp);

        // mute (I silence them locally; every client does the same)
        VRCPlayerApi[] all = GetAll();
        for (int i = 0; i < all.Length; i++)
        {
            VRCPlayerApi p = all[i];
            if (!Utilities.IsValid(p) || p.isLocal) continue;
            string pn = p.displayName;
            bool wantMuted = IsOn(mutedNames, "m:", pn);
            bool wasMuted = StrIndex(appliedMuted, pn) >= 0;
            if (wantMuted && !wasMuted)
            {
                // SetVoiceGain is a dB boost (0-24), so 0 is NOT silent. A voice range of 0 metres is.
                p.SetVoiceDistanceFar(0f);
                p.SetVoiceDistanceNear(0f);
                appliedMuted = StrAdd(appliedMuted, pn);
            }
            else if (!wantMuted && wasMuted)
            {
                p.SetVoiceDistanceFar(defaultVoiceFar);
                p.SetVoiceGain(defaultVoiceGain);
                appliedMuted = StrRemove(appliedMuted, pn);
            }
        }

        // rank changes and timeouts can change what I'm allowed to see
        RefreshAdminUI();
    }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) RefreshAdminUI();

        // only the owner writes the log, so it isn't duplicated
        if (Utilities.IsValid(player) && !player.isLocal && Networking.IsOwner(gameObject) && IsAutoJailed(player))
        {
            AddLog(player.displayName + " auto-jailed on join");
            AcceptAll();
            RequestSerialization();
        }

        ApplyState();
        UpdateUI();
    }

    public override void OnPlayerLeft(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && selectedId == player.playerId) selectedId = -1;
        if (Utilities.IsValid(player)) appliedMuted = StrRemove(appliedMuted, player.displayName);
        UpdateUI();
    }

    // ================= Per-frame / periodic =================

    void Update()
    {
        float dt = Time.deltaTime;

        if (announceTimer > 0f)
        {
            announceTimer -= dt;
            if (announceTimer <= 0f)
            {
                if (announceCanvas != null) announceCanvas.SetActive(false);
            }
            else FollowHead();
        }

        if (msgTimer > 0f)
        {
            msgTimer -= dt;
            if (msgTimer <= 0f) SetTexts(msgLabels, "");
        }

        if (reloadMinutes > 0f)
        {
            reloadTimer += dt;
            if (reloadTimer >= Mathf.Max(reloadMinutes, 0.5f) * 60f)
            {
                reloadTimer = 0f;
                ReloadRanks();
            }
        }

        if (noclipOn) NoclipTick();
        if (spectating)
        {
            if (spectateCamMode) SpectateCamTick();
            else
            {
                if (Input.GetKeyDown(KeyCode.Space)) JumpPressed(); // desktop; VR uses InputJump below
                SpectateTick();
            }
        }

        if (pendingTimer > 0f)
        {
            pendingTimer -= dt;
            if (pendingTimer <= 0f) CancelPending();
        }

        tick += dt;
        if (tick < 0.25f) return;
        tick = 0f;

        EnforceLocal();
        TryStaffSpawn();

        // a timeout starting or running out changes who is frozen / muted / jailed / promoted
        int activeTimers = ActiveTimerCount();
        if (activeTimers != lastActiveTimers)
        {
            lastActiveTimers = activeTimers;
            ApplyState();
            UpdateUI();
        }

        if (myTier > 0)
        {
            SyncWidgets();
            UpdateSliderLabels();
        }
    }

    void EnforceLocal()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (!Utilities.IsValid(lp)) return;

        // keep jailed players in the cell (also catches menu respawns)
        if (localJailed && jailPoint != null && Vector3.Distance(lp.GetPosition(), jailPoint.position) > jailRadius)
            SendToJail();

        // re-apply forced size after an avatar change
        if (sizeForced && Mathf.Abs(lp.GetAvatarEyeHeightAsMeters() - appliedSize) > 0.05f)
            lp.SetAvatarEyeHeightByMeters(appliedSize);
    }

    void UpdateSliderLabels()
    {
        SetTexts(speedLabels, "Speed: x" + speedValue.ToString("0.00"));
        SetTexts(sizeLabels, "Size: " + sizeValue.ToString("0.00") + " m");
        SetTexts(jumpLabels, "Jump: " + jumpValue.ToString("0.0"));
        SetTexts(gravLabels, "Gravity: x" + gravValue.ToString("0.00"));
    }

    // ================= Multi-panel UI =================

    void SetTexts(Text[] arr, string s)
    {
        if (arr == null) return;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null) arr[i].text = s;
        }
    }

    // Sliders, number field and text box exist once per panel. Whichever one was touched wins,
    // and the others are copied from it so every panel always shows the same values.
    float FirstValue(Slider[] arr, float fallback)
    {
        if (arr != null && arr.Length > 0 && arr[0] != null) return arr[0].value;
        return fallback;
    }

    float SyncSliders(Slider[] arr, float current)
    {
        if (arr == null) return current;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null && Mathf.Abs(arr[i].value - current) > 0.0001f)
            {
                current = arr[i].value;
                break;
            }
        }
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null && Mathf.Abs(arr[i].value - current) > 0.0001f) arr[i].value = current;
        }
        return current;
    }

    string SyncInputs(InputField[] arr, string current)
    {
        if (arr == null) return current;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null && arr[i].text != current)
            {
                current = arr[i].text;
                break;
            }
        }
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null && arr[i].text != current) arr[i].text = current;
        }
        return current;
    }

    void SyncWidgets()
    {
        if (!widgetsInit)
        {
            widgetsInit = true;
            speedValue = FirstValue(speedSliders, speedValue);
            sizeValue = FirstValue(sizeSliders, sizeValue);
            jumpValue = FirstValue(jumpSliders, jumpValue);
            gravValue = FirstValue(gravSliders, gravValue);
        }
        speedValue = SyncSliders(speedSliders, speedValue);
        sizeValue = SyncSliders(sizeSliders, sizeValue);
        jumpValue = SyncSliders(jumpSliders, jumpValue);
        gravValue = SyncSliders(gravSliders, gravValue);
        inputValue = SyncInputs(announceInputs, inputValue);
        minutesText = SyncInputs(minutesInputs, minutesText);
    }

    // Clears the message / announcement / jail-reason text box on every panel.
    void ClearInputs()
    {
        inputValue = "";
        if (announceInputs == null) return;
        for (int i = 0; i < announceInputs.Length; i++)
        {
            if (announceInputs[i] != null) announceInputs[i].text = "";
        }
    }

    void SetActives(GameObject[] arr, bool on)
    {
        if (arr == null) return;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null) arr[i].SetActive(on);
        }
    }

    // ================= UI =================

    void Notify(string msg)
    {
        SetTexts(msgLabels, msg);
        msgTimer = 3f;
    }

    void UpdateUI()
    {
        VRCPlayerApi t = VRCPlayerApi.GetPlayerById(selectedId);
        bool valid = Utilities.IsValid(t);

        SetTexts(selectedLabels, valid ? t.displayName : "(no player selected)");
        SetColors(selectedLabels, valid ? TierColor(GetTier(t)) : colorNone);

        string s = "";
        if (valid)
        {
            string n = t.displayName;
            if (IsOn(frozenNames, "f:", n)) s += "FROZEN" + Remaining("f:" + n) + "  ";
            if (IsOn(mutedNames, "m:", n)) s += "MUTED" + Remaining("m:" + n) + "  ";
            if (IsOn(jailedNames, "j:", n)) s += "JAILED" + Remaining("j:" + n) + "  ";
            else if (IsAutoJailed(t)) s += "AUTO-JAIL  ";

            int pv = PromoValue(n);
            if (pv >= 0) s += "RANK=" + TierName(pv) + Remaining("p:" + n) + "  ";

            int fi = StrIndex(fxNames, n);
            if (fi >= 0 && fi < fxSpeed.Length && fi < fxSize.Length && fi < fxJump.Length && fi < fxGrav.Length)
            {
                if (Mathf.Abs(fxSpeed[fi] - 1f) > 0.001f) s += "SPD x" + fxSpeed[fi].ToString("0.0#") + "  ";
                if (fxSize[fi] > 0.01f) s += "SIZE " + fxSize[fi].ToString("0.0#") + "m  ";
                if (fxJump[fi] >= 0f) s += "JUMP " + fxJump[fi].ToString("0.0#") + "  ";
                if (fxGrav[fi] >= 0f) s += "GRAV x" + fxGrav[fi].ToString("0.0#");
            }
        }
        SetTexts(statusLabels, s);

        UpdateLog();

        if (dropdownOpen) RefreshList();
    }

    // The log scrolls; it jumps to the newest line only if you were already at the bottom.
    void UpdateLog()
    {
        if (logLabels == null) return;
        string txt = logText == null ? "" : logText;
        if (txt == lastLogShown) return;
        lastLogShown = txt;

        for (int i = 0; i < logLabels.Length; i++)
        {
            Text lt = logLabels[i];
            if (lt == null) continue;
            ScrollRect sr = (logScrolls != null && i < logScrolls.Length) ? logScrolls[i] : null;
            bool atBottom = sr == null || sr.verticalNormalizedPosition <= 0.02f;

            lt.text = txt;
            if (logContents != null && i < logContents.Length && logContents[i] != null)
                logContents[i].sizeDelta = new Vector2(0f, lt.preferredHeight + 10f);

            if (sr != null && atBottom)
            {
                Canvas.ForceUpdateCanvases();
                sr.verticalNormalizedPosition = 0f;
            }
        }
    }

    // ================= Array helpers =================

    int StrIndex(string[] a, string v)
    {
        if (a == null) return -1;
        for (int i = 0; i < a.Length; i++) if (a[i] == v) return i;
        return -1;
    }

    string[] StrAdd(string[] a, string v)
    {
        string[] r = new string[a.Length + 1];
        for (int i = 0; i < a.Length; i++) r[i] = a[i];
        r[a.Length] = v;
        return r;
    }

    string[] StrRemoveAt(string[] a, int index)
    {
        string[] r = new string[a.Length - 1];
        int j = 0;
        for (int i = 0; i < a.Length; i++) if (i != index) r[j++] = a[i];
        return r;
    }

    string[] StrRemove(string[] a, string v)
    {
        int idx = StrIndex(a, v);
        if (idx < 0) return a;
        return StrRemoveAt(a, idx);
    }

    float[] FloatAdd(float[] a, float v)
    {
        float[] r = new float[a.Length + 1];
        for (int i = 0; i < a.Length; i++) r[i] = a[i];
        r[a.Length] = v;
        return r;
    }

    float[] FloatRemoveAt(float[] a, int index)
    {
        float[] r = new float[a.Length - 1];
        int j = 0;
        for (int i = 0; i < a.Length; i++) if (i != index) r[j++] = a[i];
        return r;
    }

    double[] DoubleAdd(double[] a, double v)
    {
        double[] r = new double[a.Length + 1];
        for (int i = 0; i < a.Length; i++) r[i] = a[i];
        r[a.Length] = v;
        return r;
    }

    double[] DoubleRemoveAt(double[] a, int index)
    {
        double[] r = new double[a.Length - 1];
        int j = 0;
        for (int i = 0; i < a.Length; i++) if (i != index) r[j++] = a[i];
        return r;
    }

    int[] IntAdd(int[] a, int v)
    {
        int[] r = new int[a.Length + 1];
        for (int i = 0; i < a.Length; i++) r[i] = a[i];
        r[a.Length] = v;
        return r;
    }

    int[] IntRemoveAt(int[] a, int index)
    {
        int[] r = new int[a.Length - 1];
        int j = 0;
        for (int i = 0; i < a.Length; i++) if (i != index) r[j++] = a[i];
        return r;
    }
}