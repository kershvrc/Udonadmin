// Place in Assets/Editor/UdonAdminUIBuilder.cs
// Menus (Tools > Udon Admin System):
//   Create UI Prefab
//   Assign Scene Pickups
//   Set Noclip Roots From Selection
//   Register Selected Panel Copy
using System.Collections.Generic;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.Udon;

public static class UdonAdminUIBuilder
{
    const float W = 1260f;
    const float H = 560f;
    const float LX = -420f; // left column centre   (players + actions)
    const float MX = 0f;    // middle column centre (effects + announcements)
    const float RX = 420f;  // right column centre  (action log)

    static Font font;
    static List<GameObject> gateObjs;
    static List<int> gatePerms;

    // filled in by MakePlayerList
    static GameObject listGO;
    static ScrollRect listScroll;
    static RectTransform listContent;
    static GameObject[] listRowGOs;
    static Text[] listRowTexts;

    [MenuItem("Tools/KershVRC/Udon Admin System/Create UI Prefab")]
    static void Create()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        gateObjs = new List<GameObject>();
        gatePerms = new List<int>();

        // Root: holds the admin logic
        GameObject root = new GameObject("UdonAdminSystem");
        UdonAdminSystem admin = UdonSharpUndo.AddComponent<UdonAdminSystem>(root);
        UdonBehaviour udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(admin);

        // ---------- Admin canvas (hidden for players with no tier) ----------
        GameObject canvasGO = new GameObject("AdminCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(root.transform, false);
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasGO.AddComponent<GraphicRaycaster>();
        RectTransform crt = canvasGO.GetComponent<RectTransform>();
        crt.sizeDelta = new Vector2(W, H);
        crt.localScale = Vector3.one * 0.001f; // 1.26m x 0.56m in world

        BoxCollider col = canvasGO.AddComponent<BoxCollider>();
        col.size = new Vector3(W, H, 10f);
        col.isTrigger = true;
        canvasGO.AddComponent<VRCUiShape>();

        RectTransform bg = NewRect(canvasGO.transform, "Background");
        bg.anchorMin = Vector2.zero;
        bg.anchorMax = Vector2.one;
        bg.offsetMin = Vector2.zero;
        bg.offsetMax = Vector2.zero;
        Image bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = new Color(0.07f, 0.07f, 0.10f, 0.94f);
        bgImg.raycastTarget = false;

        Transform p = canvasGO.transform;

        Color nav = new Color(0.22f, 0.24f, 0.35f);
        Color act = new Color(0.18f, 0.35f, 0.55f);
        Color warn = new Color(0.55f, 0.25f, 0.2f);
        Color good = new Color(0.20f, 0.50f, 0.30f);
        Color dim = new Color(0.6f, 0.6f, 0.7f);
        Color blue = new Color(0.7f, 0.8f, 1f);

        // =====================================================================
        // LEFT COLUMN: player picker + actions
        // =====================================================================
        MakeText(p, "Title", "ADMIN PANEL", new Vector2(LX, 256), new Vector2(400, 36), 28, blue, FontStyle.Bold, TextAnchor.MiddleCenter);
        Text tier = MakeText(p, "TierLabel", "", new Vector2(LX, 228), new Vector2(400, 28), 18, dim, FontStyle.Normal, TextAnchor.MiddleCenter);
        Text selected = MakeDropdownHeader(p, udon, new Vector2(LX, 188), new Vector2(400, 46));
        Text status = MakeText(p, "StatusLabel", "", new Vector2(LX, 150), new Vector2(400, 28), 17, new Color(1f, 0.45f, 0.4f), FontStyle.Bold, TextAnchor.MiddleCenter);

        Vector2 b3 = new Vector2(124, 46);
        Vector2 b2 = new Vector2(196, 44);
        float c0 = LX - 135f;
        float c1 = LX;
        float c2 = LX + 135f;

        // rooms
        Gate(MakeButton(p, udon, "Admin Room", "GotoAdminRoom", new Vector2(LX - 102f, 108), b2, act), UdonAdminSystem.P_ADMINROOM);
        Gate(MakeButton(p, udon, "VIP Room", "GotoVipRoom", new Vector2(LX + 102f, 108), b2, act), UdonAdminSystem.P_VIPROOM);

        // teleports
        Gate(MakeButton(p, udon, "Go To", "GotoSelected", new Vector2(c0, 56), b3, act), UdonAdminSystem.P_GOTO);
        Gate(MakeButton(p, udon, "Bring", "BringSelected", new Vector2(c1, 56), b3, act), UdonAdminSystem.P_BRING);
        Gate(MakeButton(p, udon, "To Spawn", "SpawnSelected", new Vector2(c2, 56), b3, act), UdonAdminSystem.P_SPAWN);

        // restrictions (timed when minutes are entered below; jail uses the text box as its reason)
        Gate(MakeButton(p, udon, "Freeze", "ToggleFreeze", new Vector2(c0, 4), b3, warn), UdonAdminSystem.P_FREEZE);
        Gate(MakeButton(p, udon, "Mute", "ToggleMute", new Vector2(c1, 4), b3, warn), UdonAdminSystem.P_MUTE);
        Gate(MakeButton(p, udon, "Jail", "ToggleJail", new Vector2(c2, 4), b3, warn), UdonAdminSystem.P_JAIL);

        // ranks + spectate
        Gate(MakeButton(p, udon, "Promote", "PromoteSelected", new Vector2(c0, -48), b3, good), UdonAdminSystem.P_PROMOTE);
        Gate(MakeButton(p, udon, "Demote", "DemoteSelected", new Vector2(c1, -48), b3, warn), UdonAdminSystem.P_PROMOTE);
        Gate(MakeButton(p, udon, "Spectate", "ToggleSpectate", new Vector2(c2, -48), b3, act), UdonAdminSystem.P_SPECTATE);

        // noclip + the timeout number field
        Gate(MakeButton(p, udon, "Noclip", "ToggleNoclip", new Vector2(LX - 102f, -100), b2, act), UdonAdminSystem.P_NOCLIP);
        GameObject timeoutGroup = Gate(MakeGroup(p, "TimeoutGroup"), UdonAdminSystem.P_TIMEOUT);
        MakeText(timeoutGroup.transform, "TimeoutLabel", "Mins:", new Vector2(LX + 45f, -100), new Vector2(90, 40), 20, dim, FontStyle.Bold, TextAnchor.MiddleCenter);
        InputField minutes = MakeInput(timeoutGroup.transform, "MinutesInput", "0", new Vector2(LX + 150f, -100), new Vector2(120, 44));
        minutes.contentType = InputField.ContentType.IntegerNumber;
        minutes.characterLimit = 5;

        // destructive actions (these open the confirm bar below)
        Gate(MakeButton(p, udon, "Reset Pickups", "AskResetPickups", new Vector2(LX - 102f, -152), b2, warn), UdonAdminSystem.P_PICKUPS);
        Gate(MakeButton(p, udon, "Clear All", "AskClearAll", new Vector2(LX + 102f, -152), b2, warn), UdonAdminSystem.P_CLEARALL);

        // confirm bar: covers the destructive row while a confirmation is pending
        GameObject confirm = MakeGroup(p, "ConfirmGroup");
        RectTransform cbg = NewRect(confirm.transform, "ConfirmBackground");
        cbg.anchoredPosition = new Vector2(LX, -152f);
        cbg.sizeDelta = new Vector2(404f, 56f);
        Image cbgImg = cbg.gameObject.AddComponent<Image>(); // raycast target on: blocks the buttons underneath
        cbgImg.color = new Color(0.30f, 0.12f, 0.12f, 1f);
        Text confirmLabel = MakeText(confirm.transform, "ConfirmLabel", "Are you sure?", new Vector2(LX - 100f, -152f), new Vector2(190, 48), 20, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
        MakeButton(confirm.transform, udon, "Confirm", "ConfirmPending", new Vector2(LX + 52f, -152f), new Vector2(96, 40), good);
        MakeButton(confirm.transform, udon, "Cancel", "CancelPending", new Vector2(LX + 156f, -152f), new Vector2(96, 40), nav);
        confirm.SetActive(false);

        Text msg = MakeText(p, "MessageLabel", "", new Vector2(LX, -240), new Vector2(400, 28), 18, new Color(1f, 0.85f, 0.4f), FontStyle.Bold, TextAnchor.MiddleCenter);

        // the player list opens over the left column, so it is created after the other left-column widgets
        MakePlayerList(p, udon);

        // =====================================================================
        // MIDDLE COLUMN: effects + announcements
        // =====================================================================
        MakeText(p, "EffectsTitle", "PLAYER EFFECTS", new Vector2(MX, 256), new Vector2(400, 36), 24, blue, FontStyle.Bold, TextAnchor.MiddleCenter);

        Text speedLabel; Slider speedSlider;
        Text sizeLabel; Slider sizeSlider;
        Text jumpLabel; Slider jumpSlider;
        Text gravLabel; Slider gravSlider;
        MakeFxGroup(p, udon, "SpeedGroup", "SpeedLabel", "Speed: x1.00", "SpeedSlider", MX, 214f, 0f, 3f, 1f, "ApplySpeed", "ResetSpeed", UdonAdminSystem.P_SPEED, act, nav, out speedLabel, out speedSlider);
        MakeFxGroup(p, udon, "SizeGroup", "SizeLabel", "Size: 1.30 m", "SizeSlider", MX, 138f, 0.25f, 5f, 1.3f, "ApplySize", "ResetSize", UdonAdminSystem.P_SIZE, act, nav, out sizeLabel, out sizeSlider);
        MakeFxGroup(p, udon, "JumpGroup", "JumpLabel", "Jump: 3.0", "JumpSlider", MX, 62f, 0f, 10f, 3f, "ApplyJump", "ResetJump", UdonAdminSystem.P_JUMP, act, nav, out jumpLabel, out jumpSlider);
        MakeFxGroup(p, udon, "GravGroup", "GravLabel", "Gravity: x1.00", "GravSlider", MX, -14f, 0f, 4f, 1f, "ApplyGrav", "ResetGrav", UdonAdminSystem.P_GRAV, act, nav, out gravLabel, out gravSlider);

        GameObject announceGroup = Gate(MakeGroup(p, "AnnounceGroup"), UdonAdminSystem.P_TEXTBOX);
        MakeText(announceGroup.transform, "AnnounceTitle", "ANNOUNCE / MESSAGE / JAIL REASON", new Vector2(MX, -92), new Vector2(400, 30), 19, blue, FontStyle.Bold, TextAnchor.MiddleCenter);
        InputField input = MakeInput(announceGroup.transform, "AnnounceInput", "Type a message or reason...", new Vector2(MX, -132), new Vector2(380, 44));
        Gate(MakeButton(announceGroup.transform, udon, "Announce All", "SendAnnouncement", new Vector2(MX - 97f, -184), new Vector2(190, 40), act), UdonAdminSystem.P_ANNOUNCE);
        Gate(MakeButton(announceGroup.transform, udon, "Msg Selected", "MessageSelected", new Vector2(MX + 97f, -184), new Vector2(190, 40), act), UdonAdminSystem.P_MESSAGE);

        // =====================================================================
        // RIGHT COLUMN: scrolling action log
        // =====================================================================
        // spectate camera view (top): shows the watched player's view while Spectate is on
        RenderTexture camTex = GetOrCreateRenderTexture();
        GameObject viewGroup = Gate(MakeGroup(p, "SpectateGroup"), UdonAdminSystem.P_SPECTATE);
        Text viewTitle = MakeText(viewGroup.transform, "SpectateTitle", "SPECTATE CAM", new Vector2(RX, 262), new Vector2(400, 30), 20, blue, FontStyle.Bold, TextAnchor.MiddleCenter);
        RectTransform frame = NewRect(viewGroup.transform, "SpectateFrame");
        frame.anchoredPosition = new Vector2(RX, 148f);
        frame.sizeDelta = new Vector2(392f, 220f);
        Image frameImg = frame.gameObject.AddComponent<Image>();
        frameImg.color = new Color(0f, 0f, 0f, 0.6f);
        frameImg.raycastTarget = false;
        Text viewHint = MakeText(viewGroup.transform, "SpectateHint", "Pick a player in the list,\nthen press Spectate", new Vector2(RX, 148f), new Vector2(360, 70), 20, dim, FontStyle.Normal, TextAnchor.MiddleCenter);
        RectTransform viewImgRT = NewRect(viewGroup.transform, "SpectateImage");
        viewImgRT.anchoredPosition = new Vector2(RX, 148f);
        viewImgRT.sizeDelta = new Vector2(384f, 216f);
        RawImage viewImg = viewImgRT.gameObject.AddComponent<RawImage>();
        viewImg.texture = camTex;
        viewImg.raycastTarget = false;
        viewImgRT.gameObject.SetActive(false);

        // action log (below)
        GameObject logGroup = Gate(MakeGroup(p, "LogGroup"), UdonAdminSystem.P_LOG);
        MakeText(logGroup.transform, "LogTitle", "ACTION LOG", new Vector2(RX, 20), new Vector2(400, 30), 20, blue, FontStyle.Bold, TextAnchor.MiddleCenter);
        RectTransform logContent;
        ScrollRect logScroll = MakeScroll(logGroup.transform, "LogScroll", "LogContent", new Vector2(RX, -125f), new Vector2(400f, 250f), new Color(0f, 0f, 0f, 0.35f), out logContent);
        RectTransform logTextRT = NewRect(logContent, "LogLabel");
        logTextRT.anchorMin = Vector2.zero;
        logTextRT.anchorMax = Vector2.one;
        logTextRT.offsetMin = new Vector2(4f, 4f);
        logTextRT.offsetMax = new Vector2(-4f, -4f);
        Text log = logTextRT.gameObject.AddComponent<Text>();
        log.font = font;
        log.fontSize = 16;
        log.color = new Color(0.85f, 0.9f, 1f);
        log.alignment = TextAnchor.UpperLeft;
        log.horizontalOverflow = HorizontalWrapMode.Wrap;
        log.verticalOverflow = VerticalWrapMode.Overflow;
        log.raycastTarget = false;

        // ---------- Spectate camera (renders into a texture; only switched on while watching someone) ----------
        GameObject camGO = new GameObject("SpectateCamera");
        camGO.transform.SetParent(root.transform, false);
        Camera cam = camGO.AddComponent<Camera>();
        cam.targetTexture = camTex;
        cam.fieldOfView = 80f;
        cam.nearClipPlane = 0.05f;
        cam.depth = -10f;
        cam.allowHDR = false;
        cam.allowMSAA = false;
        cam.stereoTargetEye = StereoTargetEyeMask.None;
        cam.cullingMask = ~((1 << 5) | (1 << 12)); // leave out the UI layers so the panel itself isn't in the shot
        cam.enabled = false;

        // ---------- Announcement banner (separate canvas, shown to everyone) ----------
        RectTransform bannerRT = NewRect(root.transform, "AnnouncementBanner");
        bannerRT.sizeDelta = new Vector2(700, 160);
        bannerRT.localScale = Vector3.one * 0.0012f; // the script re-applies its own Banner Scale at start
        Canvas bannerCanvas = bannerRT.gameObject.AddComponent<Canvas>();
        bannerCanvas.renderMode = RenderMode.WorldSpace;
        Image bannerBg = bannerRT.gameObject.AddComponent<Image>();
        bannerBg.color = new Color(0f, 0f, 0f, 0.8f);
        bannerBg.raycastTarget = false;
        Text bannerText = MakeText(bannerRT, "BannerText", "", Vector2.zero, new Vector2(670, 140), 34, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
        bannerText.horizontalOverflow = HorizontalWrapMode.Wrap;
        bannerText.verticalOverflow = VerticalWrapMode.Truncate;
        bannerRT.gameObject.SetActive(false);

        // ---------- Assign script references ----------
        admin.adminPanels = new GameObject[] { canvasGO };
        admin.tierLabels = new Text[] { tier };
        admin.selectedLabels = new Text[] { selected };
        admin.statusLabels = new Text[] { status };
        admin.msgLabels = new Text[] { msg };
        admin.speedSliders = new Slider[] { speedSlider };
        admin.speedLabels = new Text[] { speedLabel };
        admin.sizeSliders = new Slider[] { sizeSlider };
        admin.sizeLabels = new Text[] { sizeLabel };
        admin.jumpSliders = new Slider[] { jumpSlider };
        admin.jumpLabels = new Text[] { jumpLabel };
        admin.gravSliders = new Slider[] { gravSlider };
        admin.gravLabels = new Text[] { gravLabel };
        admin.announceInputs = new InputField[] { input };
        admin.minutesInputs = new InputField[] { minutes };
        admin.logLabels = new Text[] { log };
        admin.logScrolls = new ScrollRect[] { logScroll };
        admin.logContents = new RectTransform[] { logContent };
        admin.confirmGroups = new GameObject[] { confirm };
        admin.confirmLabels = new Text[] { confirmLabel };
        admin.dropdownLists = new GameObject[] { listGO };
        admin.listScrolls = new ScrollRect[] { listScroll };
        admin.listContents = new RectTransform[] { listContent };
        admin.rowObjects = listRowGOs;
        admin.rowTexts = listRowTexts;
        admin.spectateCamera = cam;
        admin.spectateViews = new GameObject[] { viewImgRT.gameObject };
        admin.spectateHints = new GameObject[] { viewHint.gameObject };
        admin.spectateTitles = new Text[] { viewTitle };
        admin.announceCanvas = bannerRT.gameObject;
        admin.announceBannerText = bannerText;
        admin.gateObjects = gateObjs.ToArray();
        admin.gatePerms = gatePerms.ToArray();
        admin.ApplyProxyModifications();
        EditorUtility.SetDirty(admin);

        // ---------- Save prefab ----------
        string dir = "Assets/UdonAdminSystem";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets", "UdonAdminSystem");
        string path = AssetDatabase.GenerateUniqueAssetPath(dir + "/UdonAdminSystem.prefab");
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);

        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
        Debug.Log("Udon Admin System prefab created at " + path + ". In the scene: fill in the tier name lists and assign the Jail Point, Admin Room Point, VIP Room Point, Staff Spawn Point and Noclip Roots.");
    }

    [MenuItem("Tools/KershVRC/Udon Admin System/Assign Scene Pickups")]
    static void AssignPickups()
    {
        UdonAdminSystem admin = Object.FindObjectOfType<UdonAdminSystem>();
        if (admin == null)
        {
            EditorUtility.DisplayDialog("Udon Admin System", "No UdonAdminSystem found in the open scene. Drag the prefab in first.", "OK");
            return;
        }

        VRCObjectSync[] syncs = Object.FindObjectsOfType<VRCObjectSync>();
        List<VRCObjectSync> list = new List<VRCObjectSync>();
        for (int i = 0; i < syncs.Length; i++)
        {
            if (syncs[i].GetComponent<VRCPickup>() != null) list.Add(syncs[i]);
        }

        admin.objectSyncs = list.ToArray();
        admin.ApplyProxyModifications();
        EditorUtility.SetDirty(admin);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(admin.gameObject.scene);
        Debug.Log("Udon Admin System: assigned " + list.Count + " pickups (objects with both VRCPickup and VRCObjectSync).");
    }

    // Select the GameObjects that hold your world's solid geometry (floors, walls, props) in the Hierarchy,
    // then run this. Noclip switches off the solid colliders under them for the player using it.
    [MenuItem("Tools/KershVRC/Udon Admin System/Set Noclip Roots From Selection")]
    static void SetNoclipRoots()
    {
        UdonAdminSystem admin = Object.FindObjectOfType<UdonAdminSystem>();
        GameObject[] sel = Selection.gameObjects;
        if (admin == null || sel == null || sel.Length == 0)
        {
            EditorUtility.DisplayDialog("Udon Admin System", "Select your world-geometry objects in the Hierarchy first. The scene also needs the UdonAdminSystem prefab.", "OK");
            return;
        }

        List<GameObject> keep = new List<GameObject>();
        for (int i = 0; i < sel.Length; i++)
        {
            // never include the admin object itself: its own panel colliders must keep working
            if (sel[i].GetComponentInParent<UdonAdminSystem>() == null) keep.Add(sel[i]);
        }

        admin.noclipRoots = keep.ToArray();
        admin.ApplyProxyModifications();
        EditorUtility.SetDirty(admin);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(admin.gameObject.scene);
        Debug.Log("Udon Admin System: noclip will switch off the solid colliders under " + keep.Count + " object(s).");
    }

    // Select a DUPLICATE of the scene's AdminCanvas (e.g. one you placed on your handheld menu) and run this.
    // It plugs that copy's labels, sliders, inputs, lists and tier-gated buttons into the same UdonAdminSystem,
    // so both panels show and control the same state.
    [MenuItem("Tools/KershVRC/Udon Admin System/Register Selected Panel Copy")]
    static void RegisterPanelCopy()
    {
        GameObject copy = Selection.activeGameObject;
        UdonAdminSystem admin = Object.FindObjectOfType<UdonAdminSystem>();
        if (admin == null || copy == null)
        {
            EditorUtility.DisplayDialog("Udon Admin System", "Select the duplicated panel (a copy of AdminCanvas) in the scene first. The scene also needs the UdonAdminSystem prefab.", "OK");
            return;
        }
        if (admin.adminPanels == null || admin.adminPanels.Length == 0 || admin.adminPanels[0] == null)
        {
            EditorUtility.DisplayDialog("Udon Admin System", "The original AdminCanvas isn't assigned on the UdonAdminSystem.", "OK");
            return;
        }
        if (System.Array.IndexOf(admin.adminPanels, copy) >= 0)
        {
            EditorUtility.DisplayDialog("Udon Admin System", "That panel is already registered.", "OK");
            return;
        }

        Transform original = admin.adminPanels[0].transform;
        Transform c = copy.transform;
        if (c == original)
        {
            EditorUtility.DisplayDialog("Udon Admin System", "That's the original panel. Duplicate it (Ctrl+D) and select the copy.", "OK");
            return;
        }
        if (FindDeep(c, "PlayerList") == null || FindDeep(c, "ConfirmGroup") == null || FindDeep(c, "LogScroll") == null || FindDeep(c, "SpectateImage") == null)
        {
            EditorUtility.DisplayDialog("Udon Admin System", "That copy is missing parts of the current panel (it was made from an older prefab). Rebuild the prefab and duplicate its AdminCanvas again.", "OK");
            return;
        }

        admin.adminPanels = Append(admin.adminPanels, copy);
        admin.tierLabels = AppendIf(admin.tierLabels, GetIn<Text>(c, "TierLabel"));
        admin.selectedLabels = AppendIf(admin.selectedLabels, GetIn<Text>(c, "SelectedLabel"));
        admin.statusLabels = AppendIf(admin.statusLabels, GetIn<Text>(c, "StatusLabel"));
        admin.msgLabels = AppendIf(admin.msgLabels, GetIn<Text>(c, "MessageLabel"));
        admin.speedLabels = AppendIf(admin.speedLabels, GetIn<Text>(c, "SpeedLabel"));
        admin.sizeLabels = AppendIf(admin.sizeLabels, GetIn<Text>(c, "SizeLabel"));
        admin.jumpLabels = AppendIf(admin.jumpLabels, GetIn<Text>(c, "JumpLabel"));
        admin.gravLabels = AppendIf(admin.gravLabels, GetIn<Text>(c, "GravLabel"));
        admin.speedSliders = AppendIf(admin.speedSliders, GetIn<Slider>(c, "SpeedSlider"));
        admin.sizeSliders = AppendIf(admin.sizeSliders, GetIn<Slider>(c, "SizeSlider"));
        admin.jumpSliders = AppendIf(admin.jumpSliders, GetIn<Slider>(c, "JumpSlider"));
        admin.gravSliders = AppendIf(admin.gravSliders, GetIn<Slider>(c, "GravSlider"));
        admin.announceInputs = AppendIf(admin.announceInputs, GetIn<InputField>(c, "AnnounceInput"));
        admin.minutesInputs = AppendIf(admin.minutesInputs, GetIn<InputField>(c, "MinutesInput"));
        admin.logLabels = AppendIf(admin.logLabels, GetIn<Text>(c, "LogLabel"));
        admin.logScrolls = AppendIf(admin.logScrolls, GetIn<ScrollRect>(c, "LogScroll"));
        admin.logContents = AppendIf(admin.logContents, GetIn<RectTransform>(c, "LogContent"));
        admin.confirmLabels = AppendIf(admin.confirmLabels, GetIn<Text>(c, "ConfirmLabel"));
        admin.confirmGroups = Append(admin.confirmGroups, FindDeep(c, "ConfirmGroup").gameObject);
        admin.spectateTitles = AppendIf(admin.spectateTitles, GetIn<Text>(c, "SpectateTitle"));
        admin.spectateViews = Append(admin.spectateViews, FindDeep(c, "SpectateImage").gameObject);
        Transform hintT = FindDeep(c, "SpectateHint");
        if (hintT != null) admin.spectateHints = Append(admin.spectateHints, hintT.gameObject);

        // player dropdown: the list panel, its scroll view, its rows (LIST_ROWS per panel)
        admin.dropdownLists = Append(admin.dropdownLists, FindDeep(c, "PlayerList").gameObject);
        admin.listScrolls = AppendIf(admin.listScrolls, GetIn<ScrollRect>(c, "PlayerListScroll"));
        admin.listContents = AppendIf(admin.listContents, GetIn<RectTransform>(c, "PlayerListContent"));
        for (int r = 0; r < UdonAdminSystem.LIST_ROWS; r++)
        {
            Transform row = FindDeep(c, "PlayerRow" + r);
            admin.rowObjects = Append(admin.rowObjects, row != null ? row.gameObject : null);
            admin.rowTexts = Append(admin.rowTexts, GetIn<Text>(c, "RowText" + r));
        }

        // tier-gated buttons/groups: find the matching object in the copy by its path under the canvas
        List<GameObject> gos = new List<GameObject>();
        List<int> perms = new List<int>();
        int n = admin.gateObjects == null ? 0 : admin.gateObjects.Length;
        for (int i = 0; i < n; i++)
        {
            gos.Add(admin.gateObjects[i]);
            perms.Add(admin.gatePerms[i]);
        }
        for (int i = 0; i < n; i++)
        {
            GameObject g = admin.gateObjects[i];
            if (g == null || !g.transform.IsChildOf(original)) continue;
            string rel = AnimationUtility.CalculateTransformPath(g.transform, original);
            Transform match = c.Find(rel);
            if (match != null)
            {
                gos.Add(match.gameObject);
                perms.Add(admin.gatePerms[i]);
            }
        }
        admin.gateObjects = gos.ToArray();
        admin.gatePerms = perms.ToArray();

        admin.ApplyProxyModifications();
        EditorUtility.SetDirty(admin);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(admin.gameObject.scene);
        Debug.Log("Udon Admin System: registered panel '" + copy.name + "'. Panels now: " + admin.adminPanels.Length);
    }

    static T[] Append<T>(T[] arr, T v)
    {
        List<T> l = new List<T>();
        if (arr != null) l.AddRange(arr);
        l.Add(v);
        return l.ToArray();
    }

    static T[] AppendIf<T>(T[] arr, T v) where T : Object
    {
        if (v == null) return arr;
        return Append(arr, v);
    }

    static T GetIn<T>(Transform root, string name) where T : Component
    {
        Transform t = FindDeep(root, name);
        return t == null ? null : t.GetComponent<T>();
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform r = FindDeep(root.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    // ================= UI building helpers =================

    // One shared texture the spectate camera draws into and every panel's picture shows.
    static RenderTexture GetOrCreateRenderTexture()
    {
        string dir = "Assets/UdonAdminSystem";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets", "UdonAdminSystem");
        string path = dir + "/SpectateCam.renderTexture";
        RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(path);
        if (rt == null)
        {
            rt = new RenderTexture(512, 288, 16, RenderTextureFormat.ARGB32);
            rt.name = "SpectateCam";
            AssetDatabase.CreateAsset(rt, path);
        }
        return rt;
    }

    static GameObject Gate(GameObject go, int perm)
    {
        gateObjs.Add(go);
        gatePerms.Add(perm);
        return go;
    }

    static RectTransform NewRect(Transform parent, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static GameObject MakeGroup(Transform parent, string name)
    {
        RectTransform rt = NewRect(parent, name);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        return rt.gameObject;
    }

    static Text MakeText(Transform parent, string name, string content, Vector2 pos, Vector2 size, int fontSize, Color color, FontStyle style, TextAnchor anchor)
    {
        RectTransform rt = NewRect(parent, name);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Text t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = content;
        t.fontSize = fontSize;
        t.fontStyle = style;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static GameObject MakeButton(Transform parent, UdonBehaviour udon, string label, string eventName, Vector2 pos, Vector2 size, Color color)
    {
        RectTransform rt = NewRect(parent, label + " Button");
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Image img = rt.gameObject.AddComponent<Image>();
        img.color = color;

        Button b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;

        MakeText(rt, "Label", label, Vector2.zero, size, 22, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);

        // OnClick -> UdonBehaviour.SendCustomEvent(eventName)
        UnityEventTools.AddStringPersistentListener(b.onClick, new UnityAction<string>(udon.SendCustomEvent), eventName);
        return rt.gameObject;
    }

    static InputField MakeInput(Transform parent, string name, string placeholderText, Vector2 pos, Vector2 size)
    {
        RectTransform rt = NewRect(parent, name);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Image img = rt.gameObject.AddComponent<Image>();
        img.color = new Color(0.15f, 0.15f, 0.2f);

        Vector2 inner = new Vector2(size.x - 16f, size.y - 6f);
        Text ph = MakeText(rt, "Placeholder", placeholderText, Vector2.zero, inner, 20, new Color(1f, 1f, 1f, 0.4f), FontStyle.Italic, TextAnchor.MiddleLeft);
        Text txt = MakeText(rt, "Text", "", Vector2.zero, inner, 20, Color.white, FontStyle.Normal, TextAnchor.MiddleLeft);

        InputField input = rt.gameObject.AddComponent<InputField>();
        input.targetGraphic = img;
        input.placeholder = ph;
        input.textComponent = txt;
        input.characterLimit = 120;
        return input;
    }

    static Slider MakeSlider(Transform parent, string name, Vector2 pos, float width, float min, float max, float value)
    {
        RectTransform rt = NewRect(parent, name);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(width, 30f);

        // near-invisible graphic so the whole row receives pointer events
        Image hit = rt.gameObject.AddComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0.01f);

        RectTransform track = NewRect(rt, "Background");
        track.anchorMin = new Vector2(0f, 0.5f);
        track.anchorMax = new Vector2(1f, 0.5f);
        track.sizeDelta = new Vector2(0f, 8f);
        track.anchoredPosition = Vector2.zero;
        Image trackImg = track.gameObject.AddComponent<Image>();
        trackImg.color = new Color(0.2f, 0.2f, 0.28f);
        trackImg.raycastTarget = false;

        RectTransform fillArea = NewRect(rt, "Fill Area");
        fillArea.anchorMin = new Vector2(0f, 0.5f);
        fillArea.anchorMax = new Vector2(1f, 0.5f);
        fillArea.offsetMin = new Vector2(8f, -4f);
        fillArea.offsetMax = new Vector2(-8f, 4f);

        RectTransform fill = NewRect(fillArea, "Fill");
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.sizeDelta = new Vector2(10f, 0f);
        Image fillImg = fill.gameObject.AddComponent<Image>();
        fillImg.color = new Color(0.3f, 0.55f, 0.9f);
        fillImg.raycastTarget = false;

        RectTransform handleArea = NewRect(rt, "Handle Slide Area");
        handleArea.anchorMin = Vector2.zero;
        handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = new Vector2(10f, 0f);
        handleArea.offsetMax = new Vector2(-10f, 0f);

        RectTransform handle = NewRect(handleArea, "Handle");
        handle.anchorMin = Vector2.zero;
        handle.anchorMax = new Vector2(0f, 1f);
        handle.sizeDelta = new Vector2(20f, 0f);
        Image handleImg = handle.gameObject.AddComponent<Image>();
        handleImg.color = new Color(0.9f, 0.92f, 1f);

        Slider s = rt.gameObject.AddComponent<Slider>();
        s.fillRect = fill;
        s.handleRect = handle;
        s.targetGraphic = handleImg;
        s.direction = Slider.Direction.LeftToRight;
        s.minValue = min;
        s.maxValue = max;
        s.value = value;
        return s;
    }

    // A label + slider + Apply + Reset row, gated by one permission.
    static void MakeFxGroup(Transform parent, UdonBehaviour udon, string groupName, string labelName, string labelText,
        string sliderName, float cx, float labelY, float min, float max, float value,
        string applyEvent, string resetEvent, int perm, Color act, Color nav, out Text label, out Slider slider)
    {
        GameObject group = Gate(MakeGroup(parent, groupName), perm);
        label = MakeText(group.transform, labelName, labelText, new Vector2(cx, labelY), new Vector2(400f, 26f), 20, Color.white, FontStyle.Normal, TextAnchor.MiddleCenter);
        float rowY = labelY - 32f;
        slider = MakeSlider(group.transform, sliderName, new Vector2(cx - 110f, rowY), 200f, min, max, value);
        MakeButton(group.transform, udon, "Apply", applyEvent, new Vector2(cx + 62f, rowY), new Vector2(84f, 40f), act);
        MakeButton(group.transform, udon, "Reset", resetEvent, new Vector2(cx + 150f, rowY), new Vector2(84f, 40f), nav);
    }

    // A vertical scroll view with a draggable scrollbar. The caller fills `content`.
    static ScrollRect MakeScroll(Transform parent, string name, string contentName, Vector2 pos, Vector2 size, Color bg, out RectTransform content)
    {
        RectTransform rt = NewRect(parent, name);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = rt.gameObject.AddComponent<Image>(); // raycast target on, so dragging anywhere scrolls
        img.color = bg;

        RectTransform viewport = NewRect(rt, "Viewport");
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(4f, 4f);
        viewport.offsetMax = new Vector2(-20f, -4f);
        viewport.gameObject.AddComponent<RectMask2D>();
        Image vimg = viewport.gameObject.AddComponent<Image>();
        vimg.color = new Color(0f, 0f, 0f, 0.01f);

        content = NewRect(viewport, contentName);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, size.y);

        // scrollbar on the right edge
        RectTransform sbRT = NewRect(rt, "Scrollbar");
        sbRT.anchorMin = new Vector2(1f, 0f);
        sbRT.anchorMax = new Vector2(1f, 1f);
        sbRT.pivot = new Vector2(1f, 0.5f);
        sbRT.sizeDelta = new Vector2(14f, 0f);
        sbRT.anchoredPosition = Vector2.zero;
        Image sbBg = sbRT.gameObject.AddComponent<Image>();
        sbBg.color = new Color(0.15f, 0.15f, 0.2f);

        RectTransform area = NewRect(sbRT, "Sliding Area");
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(2f, 2f);
        area.offsetMax = new Vector2(-2f, -2f);

        RectTransform handle = NewRect(area, "Handle");
        handle.anchorMin = Vector2.zero;
        handle.anchorMax = Vector2.one;
        handle.offsetMin = Vector2.zero;
        handle.offsetMax = Vector2.zero;
        Image handleImg = handle.gameObject.AddComponent<Image>();
        handleImg.color = new Color(0.5f, 0.55f, 0.8f);

        Scrollbar sb = sbRT.gameObject.AddComponent<Scrollbar>();
        sb.handleRect = handle;
        sb.targetGraphic = handleImg;
        sb.direction = Scrollbar.Direction.BottomToTop;

        ScrollRect sr = rt.gameObject.AddComponent<ScrollRect>();
        sr.viewport = viewport;
        sr.content = content;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;
        sr.verticalScrollbar = sb;
        sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        return sr;
    }

    // The closed dropdown: a button showing the selected player (text is coloured by role in the script).
    static Text MakeDropdownHeader(Transform parent, UdonBehaviour udon, Vector2 pos, Vector2 size)
    {
        RectTransform rt = NewRect(parent, "PlayerDropdown");
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        Image img = rt.gameObject.AddComponent<Image>();
        img.color = new Color(0.16f, 0.17f, 0.25f);

        Button b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;

        Text label = MakeText(rt, "SelectedLabel", "(no player selected)", Vector2.zero, new Vector2(size.x - 70f, size.y - 6f), 26, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
        MakeText(rt, "Arrow", "v", new Vector2(size.x / 2f - 26f, 0f), new Vector2(40f, size.y), 24, new Color(0.7f, 0.8f, 1f), FontStyle.Bold, TextAnchor.MiddleCenter);

        UnityEventTools.AddStringPersistentListener(b.onClick, new UnityAction<string>(udon.SendCustomEvent), "ToggleDropdown");
        return label;
    }

    // The open dropdown: a scrollable list with one row per possible player, hidden until the header is pressed.
    static void MakePlayerList(Transform parent, UdonBehaviour udon)
    {
        GameObject list = MakeGroup(parent, "PlayerList");

        RectTransform content;
        ScrollRect sr = MakeScroll(list.transform, "PlayerListScroll", "PlayerListContent", new Vector2(LX, -30f), new Vector2(400f, 380f), new Color(0.10f, 0.10f, 0.15f, 0.98f), out content);

        int rows = UdonAdminSystem.LIST_ROWS;
        GameObject[] rowGOs = new GameObject[rows];
        Text[] texts = new Text[rows];
        for (int r = 0; r < rows; r++)
        {
            RectTransform rt = NewRect(content, "PlayerRow" + r);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -4f - r * UdonAdminSystem.LIST_ROW_HEIGHT);
            rt.sizeDelta = new Vector2(364f, 36f);

            Image img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.2f, 0.22f, 0.32f);

            Button b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;

            texts[r] = MakeText(rt, "RowText" + r, "", Vector2.zero, new Vector2(344f, 34f), 22, Color.white, FontStyle.Bold, TextAnchor.MiddleLeft);
            UnityEventTools.AddStringPersistentListener(b.onClick, new UnityAction<string>(udon.SendCustomEvent), "PickRow" + r);
            rowGOs[r] = rt.gameObject;
        }

        list.SetActive(false);
        listGO = list;
        listScroll = sr;
        listContent = content;
        listRowGOs = rowGOs;
        listRowTexts = texts;
    }
}
