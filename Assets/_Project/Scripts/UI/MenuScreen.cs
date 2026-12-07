using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Unity.Netcode;

namespace Overpowered
{
    /// <summary>
    /// The start screen, in the pixel font. Left: the agent, the name, and the settings. Right: every open lobby
    /// (refreshed every few seconds), with Host and Refresh under it. Click a lobby to join it; a locked one asks for
    /// its password. Host opens a small form: the lobby's name and an optional password (8 or more characters).
    /// Click a field to type in it (Tab switches, Enter confirms, Esc goes back). Hidden once a connection starts.
    /// The desktop app also lists LAN games on the local network (tagged LAN, first), and its host form can make one.
    /// </summary>
    public class MenuScreen : MonoBehaviour
    {
        /// <summary>True while the start menu is on screen (gameplay input is off).</summary>
        public static bool Showing { get; private set; }

        [SerializeField] private Texture2D pixelFont;

        private enum Mode { List, HostForm, Password }
        private enum Focus { Name, LobbyName, Password }

        private const float L = -440f, R = 440f; // column centers
        private const int Rows = 6;
        private const float RefreshEvery = 5f;

        private NetBootstrap net;
        private GameObject root;
        private PixelText nameText, connecting;
        private RectTransform nameBox, outlineToggle;
        private PixelText outlineText;
        private RectTransform soundRow, musicRow, soundTrack, musicTrack, soundFill, musicFill;
        private int dragging; // 0 none, 1 sound, 2 music
        private RectTransform agentRow;
        private Image agentPortrait;
        private PixelText agentName, agentTag;
        private RectTransform switchTrack, switchKnob;

        // The lobby column
        private GameObject listGroup, formGroup, lobbyFieldGroup, passGroup;
        private RectTransform lanToggle, lanTrack, lanKnob;
        private PixelText lanText;
        private bool lanMode;
        private readonly List<OnlineLobby.Entry> shown = new List<OnlineLobby.Entry>(); // LAN games, then online lobbies
        private readonly RectTransform[] rowRects = new RectTransform[Rows];
        private readonly Image[] rowBg = new Image[Rows];
        private readonly PixelText[] rowName = new PixelText[Rows], rowInfo = new PixelText[Rows], rowTag = new PixelText[Rows], rowCount = new PixelText[Rows];
        private PixelText emptyText, listHeader, statusText, formTitle, formHint, lobbyText, passText, okLabel;
        private RectTransform soloButton;
        private RectTransform refreshButton, hostButton, okButton, backButton, lobbyBox, passBox;

        private Mode mode;
        private Focus focus;
        private string nameValue, lobbyValue = "", passValue = "";
        private string status = "";
        private bool statusError, busy, refreshing, loadedOnce;
        private string listError;
        private List<OnlineLobby.Entry> lobbies = new List<OnlineLobby.Entry>();
        private int scroll;
        private float nextRefresh;
        private OnlineLobby.Entry joinTarget;

        private static readonly Color Panel = new Color(0.06f, 0.07f, 0.1f, 0.94f);
        private static readonly Color Field = new Color(0.14f, 0.16f, 0.22f);
        private static readonly Color FieldFocus = new Color(0.2f, 0.23f, 0.31f);
        private static readonly Color Gold = new Color(0.95f, 0.85f, 0.35f);
        private static readonly Color Muted = new Color(0.7f, 0.74f, 0.82f);
        private static readonly Color Dim = new Color(0.5f, 0.53f, 0.6f);
        private static readonly Color Bad = new Color(1f, 0.45f, 0.4f);

        private void Start()
        {
            net = FindAnyObjectByType<NetBootstrap>();
            nameValue = NetBootstrap.SavedName;

            root = new GameObject("Menu", typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1780f, 1010f);
            Box("Backdrop", rt, Vector2.zero, new Vector2(4000f, 2400f), new Color(0.03f, 0.04f, 0.06f, 0.9f));
            Box("Panel", rt, Vector2.zero, rt.sizeDelta, Panel);
            Box("TopBar", rt, new Vector2(0f, 502f), new Vector2(1780f, 6f), Gold);
            Box("BottomBar", rt, new Vector2(0f, -502f), new Vector2(1780f, 6f), new Color(0.2f, 0.22f, 0.3f));
            Box("Divider", rt, new Vector2(0f, -60f), new Vector2(4f, 820f), new Color(0.16f, 0.18f, 0.24f));

            Text("Title", rt, "OVERPOWERED", 12f, PixelText.Anchor.MiddleCenter, new Vector2(0f, 405f), Gold);

            // Left column. Agent row: portrait, name and tagline. Click it to open the picker.
            agentRow = Box("AgentRow", rt, new Vector2(L, 230f), new Vector2(768f, 150f), new Color(0.24f, 0.26f, 0.33f));
            var agentInner = Box("Inner", agentRow, Vector2.zero, new Vector2(760f, 142f), Field);
            agentPortrait = Box("Portrait", agentInner, new Vector2(-305f, 0f), new Vector2(120f, 120f), Color.white).GetComponent<Image>();
            agentPortrait.preserveAspect = true;
            Text("AgentLabel", agentInner, "AGENT", 3f, PixelText.Anchor.TopLeft, new Vector2(25f, 34f), Muted);
            agentName = Text("AgentName", agentInner, "", 5f, PixelText.Anchor.TopLeft, new Vector2(25f, 2f), Color.white);
            agentTag = Text("AgentTag", agentInner, "", 3f, PixelText.Anchor.TopLeft, new Vector2(25f, -50f), new Color(0.62f, 0.66f, 0.74f));
            Text("Change", agentInner, "CHANGE", 3.5f, PixelText.Anchor.MiddleCenter, new Vector2(300f, 0f), Gold)
                .GetComponent<RectTransform>().sizeDelta = new Vector2(160f, 40f);

            Text("NameLabel", rt, "NAME", 4f, PixelText.Anchor.TopLeft, new Vector2(L - 130f, 86f), Muted);
            nameBox = Box("NameBox", rt, new Vector2(L, 40f), new Vector2(760f, 76f), Field);
            nameText = Text("NameText", nameBox, "", 5f, PixelText.Anchor.TopLeft, new Vector2(0f, -11f), Color.white, true);

            // Option row: label on the left, a switch on the right. The whole row is clickable.
            outlineToggle = Box("OutlineRow", rt, new Vector2(L, -90f), new Vector2(760f, 64f), Color.clear);
            Text("OutlineLabel", outlineToggle, "COLOR OUTLINES", 4f, PixelText.Anchor.TopLeft, Vector2.zero, Color.white)
                .GetComponent<RectTransform>().anchoredPosition = new Vector2(-130f + 14f, -16f);
            switchTrack = Box("Track", outlineToggle, new Vector2(290f, 0f), new Vector2(128f, 48f), Color.gray);
            switchKnob = Box("Knob", switchTrack, Vector2.zero, new Vector2(36f, 36f), Color.white);
            outlineText = Text("OnOff", switchTrack, "", 3f, PixelText.Anchor.MiddleCenter, Vector2.zero, Color.white);

            // Volume sliders: a label on the left, a bar on the right. Click or drag the bar.
            soundRow = Slider("SoundRow", rt, "SOUND", new Vector2(L, -175f), out soundTrack, out soundFill);
            musicRow = Slider("MusicRow", rt, "MUSIC", new Vector2(L, -250f), out musicTrack, out musicFill);
            soloButton = Button("Solo", rt, "PLAY SOLO", new Vector2(L, -370f), 760f);
            Text("SoloHint", rt, "PRACTICE ALONE WITH THE TRAINING DUMMIES", 2.6f, PixelText.Anchor.MiddleCenter, new Vector2(L, -448f), Dim)
                .GetComponent<RectTransform>().sizeDelta = new Vector2(760f, 30f);
            connecting = Text("Connecting", transform, "", 8f, PixelText.Anchor.MiddleCenter, Vector2.zero, Gold);

            BuildLobbyList(rt);
            BuildForm(rt);
            statusText = Text("Status", rt, "", 3f, PixelText.Anchor.MiddleCenter, new Vector2(R, -455f), Muted);
            statusText.GetComponent<RectTransform>().sizeDelta = new Vector2(780f, 40f);

            if (Keyboard.current != null) Keyboard.current.onTextInput += OnText;
            nextRefresh = 0f; // look for lobbies right away (this also signs in)
        }

        private void BuildLobbyList(RectTransform rt)
        {
            listGroup = new GameObject("LobbyList", typeof(RectTransform));
            var g = (RectTransform)listGroup.transform;
            g.SetParent(rt, false);
            listHeader = Text("LobbiesLabel", g, "", 4f, PixelText.Anchor.TopLeft, new Vector2(R - 130f, 318f), Muted);
            for (int i = 0; i < Rows; i++)
            {
                var row = Box("Lobby" + i, g, new Vector2(R, 245f - i * 94f), new Vector2(760f, 84f), Field);
                rowRects[i] = row;
                rowBg[i] = row.GetComponent<Image>();
                rowName[i] = Text("Name", row, "", 4f, PixelText.Anchor.TopLeft, new Vector2(0f, 8f), Color.white, true);
                rowInfo[i] = Text("Info", row, "", 3f, PixelText.Anchor.TopLeft, new Vector2(0f, -30f), Muted, true);
                rowTag[i] = Text("Tag", row, "", 3f, PixelText.Anchor.TopRight, new Vector2(0f, 4f), Gold, true);
                rowCount[i] = Text("Count", row, "", 3.5f, PixelText.Anchor.TopRight, new Vector2(0f, -28f), Color.white, true);
            }
            emptyText = Text("Empty", g, "", 4f, PixelText.Anchor.MiddleCenter, new Vector2(R, 150f), Dim);
            emptyText.GetComponent<RectTransform>().sizeDelta = new Vector2(760f, 100f);
            refreshButton = Button("Refresh", g, "REFRESH", new Vector2(R - 195f, -370f));
            hostButton = Button("Host", g, "HOST", new Vector2(R + 195f, -370f));
        }

        private void BuildForm(RectTransform rt)
        {
            formGroup = new GameObject("LobbyForm", typeof(RectTransform));
            var g = (RectTransform)formGroup.transform;
            g.SetParent(rt, false);
            formTitle = Text("FormTitle", g, "", 5f, PixelText.Anchor.MiddleCenter, new Vector2(R, 290f), Gold);
            formTitle.GetComponent<RectTransform>().sizeDelta = new Vector2(780f, 60f);

            lobbyFieldGroup = new GameObject("LobbyNameField", typeof(RectTransform));
            lobbyFieldGroup.transform.SetParent(g, false);
            Text("LobbyLabel", lobbyFieldGroup.transform, "LOBBY NAME", 4f, PixelText.Anchor.TopLeft, new Vector2(R - 130f, 196f), Muted);
            lobbyBox = Box("LobbyBox", lobbyFieldGroup.transform, new Vector2(R, 150f), new Vector2(760f, 76f), Field);
            lobbyText = Text("LobbyText", lobbyBox, "", 5f, PixelText.Anchor.TopLeft, new Vector2(0f, -11f), Color.white, true);

            passGroup = new GameObject("PasswordField", typeof(RectTransform));
            passGroup.transform.SetParent(g, false);
            Text("PassLabel", passGroup.transform, "PASSWORD", 4f, PixelText.Anchor.TopLeft, new Vector2(R - 130f, 56f), Muted);
            passBox = Box("PassBox", passGroup.transform, new Vector2(R, 10f), new Vector2(760f, 76f), Field);
            passText = Text("PassText", passBox, "", 5f, PixelText.Anchor.TopLeft, new Vector2(0f, -11f), Color.white, true);
            formHint = Text("Hint", g, "", 3f, PixelText.Anchor.TopLeft, new Vector2(R - 130f, -48f), Dim);
            formHint.GetComponent<RectTransform>().sizeDelta = new Vector2(760f, 60f);
            formHint.GetComponent<RectTransform>().anchoredPosition = new Vector2(R, -76f); // its top sits 18 below the password box

            // Desktop only: host on the local network instead of online
            lanToggle = Box("LanRow", g, new Vector2(R, -240f), new Vector2(760f, 64f), Color.clear);
            Text("LanLabel", lanToggle, "LOCAL NETWORK ONLY", 4f, PixelText.Anchor.TopLeft, Vector2.zero, Color.white)
                .GetComponent<RectTransform>().anchoredPosition = new Vector2(-130f + 14f, -16f);
            lanTrack = Box("Track", lanToggle, new Vector2(290f, 0f), new Vector2(128f, 48f), Color.gray);
            lanKnob = Box("Knob", lanTrack, Vector2.zero, new Vector2(36f, 36f), Color.white);
            lanText = Text("OnOff", lanTrack, "", 3f, PixelText.Anchor.MiddleCenter, Vector2.zero, Color.white);
            lanToggle.gameObject.SetActive(!BrowserSupport.IsBrowser);

            backButton = Button("Back", g, "BACK", new Vector2(R - 195f, -370f));
            okButton = Button("Ok", g, "CREATE", new Vector2(R + 195f, -370f));
            okLabel = okButton.GetComponentInChildren<PixelText>();
            formGroup.SetActive(false);
        }

        private void OnDestroy()
        {
            Showing = false;
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
        }

        // Printable characters come as text; Backspace, Enter and Tab are read as keys in HandleKeys (a browser does
        // not send them as text)
        private void OnText(char c)
        {
            if (root == null || !root.activeSelf || CharacterSelect.IsOpen || busy) return;
            ref string field = ref FocusedField(out int max);
            if (c >= 32 && c < 127 && field.Length < max) { field += c; AudioManager.PlayUI("type", 0.5f); }
        }

        private ref string FocusedField(out int max)
        {
            if (focus == Focus.LobbyName) { max = 20; return ref lobbyValue; }
            if (focus == Focus.Password) { max = 32; return ref passValue; }
            max = 12;
            return ref nameValue;
        }

        private float backspaceNext;

        private void HandleKeys()
        {
            var kb = Keyboard.current;
            if (kb == null || busy) return;
            if (kb.tabKey.wasPressedThisFrame) NextFocus();
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Confirm();
            bool delete = false;
            if (kb.backspaceKey.wasPressedThisFrame) { delete = true; backspaceNext = Time.unscaledTime + 0.4f; }
            else if (kb.backspaceKey.isPressed && Time.unscaledTime >= backspaceNext) { delete = true; backspaceNext = Time.unscaledTime + 0.05f; }
            if (!delete) return;
            ref string field = ref FocusedField(out _);
            if (field.Length > 0) field = field.Substring(0, field.Length - 1);
        }

        private void NextFocus()
        {
            if (mode == Mode.List) focus = Focus.Name;
            else if (mode == Mode.Password) focus = focus == Focus.Password ? Focus.Name : Focus.Password;
            else focus = focus == Focus.Name ? Focus.LobbyName : focus == Focus.LobbyName && !lanMode ? Focus.Password : Focus.Name;
        }

        private void Update()
        {
            var nm = NetworkManager.Singleton;
            bool online = nm != null && nm.IsListening;
            if (root != null) root.SetActive(!online && !CharacterSelect.IsOpen);
            Showing = root != null && !online;
            if (Showing && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) InputGate.SwallowClick();
            // A client that is still connecting sees a message instead of the menu
            connecting.Text = online && !nm.IsServer && !nm.IsConnectedClient ? "CONNECTING...\nESC TO CANCEL" : "";
            if (online || root == null) return;

            var agent = AgentCatalog.Get(AgentCatalog.Selected);
            if (agent != null)
            {
                agentName.Text = agent.displayName;
                agentName.color = agent.accent;
                agentTag.Text = agent.tagline;
                if (agent.idle != null && agent.idle.Length > 0) agentPortrait.sprite = agent.idle[(int)(Time.unscaledTime * 3f) % agent.idle.Length];
            }

            if (mode == Mode.List && !busy && Time.unscaledTime >= nextRefresh) Refresh();
            DrawLobbyColumn();
            if (CharacterSelect.IsOpen || CharacterSelect.ClosedThisFrame) return;
            HandleKeys();

            bool caret = Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f;
            nameText.Text = nameValue + (focus == Focus.Name && caret ? "_" : "");
            lobbyText.Text = lobbyValue + (focus == Focus.LobbyName && caret ? "_" : "");
            passText.Text = new string('*', passValue.Length) + (focus == Focus.Password && caret ? "_" : "");
            nameBox.GetComponent<Image>().color = focus == Focus.Name ? FieldFocus : Field;
            lobbyBox.GetComponent<Image>().color = focus == Focus.LobbyName ? FieldFocus : Field;
            passBox.GetComponent<Image>().color = focus == Focus.Password ? FieldFocus : Field;

            bool on = OutlineSettings.Enabled;
            switchTrack.GetComponent<Image>().color = on ? new Color(0.3f, 0.65f, 0.3f) : new Color(0.25f, 0.27f, 0.33f);
            switchKnob.anchoredPosition = new Vector2(on ? 40f : -40f, 0f);
            outlineText.Text = on ? "ON" : "OFF";
            outlineText.GetComponent<RectTransform>().anchoredPosition = new Vector2(on ? -22f : 22f, 0f);
            outlineText.color = on ? Color.white : new Color(0.65f, 0.67f, 0.72f);

            // Slider fills follow the saved volumes
            soundFill.sizeDelta = new Vector2(soundTrack.rect.width * GameAudioSettings.SoundVolume, soundTrack.rect.height);
            musicFill.sizeDelta = new Vector2(musicTrack.rect.width * GameAudioSettings.MusicVolume, musicTrack.rect.height);

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && mode != Mode.List && !busy) Back();

            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 p = mouse.position.ReadValue();

            if (dragging != 0)
            {
                if (mouse.leftButton.isPressed)
                {
                    if (dragging == 1) GameAudioSettings.SoundVolume = SliderValue(soundTrack, p);
                    else GameAudioSettings.MusicVolume = SliderValue(musicTrack, p);
                }
                else
                {
                    if (dragging == 1) AudioManager.PlayUI("pickup"); // a sample at the new volume
                    dragging = 0;
                }
                return;
            }

            float wheel = mouse.scroll.ReadValue().y;
            if (mode == Mode.List && wheel != 0f)
                scroll = Mathf.Clamp(scroll + (wheel < 0f ? 1 : -1), 0, Mathf.Max(0, shown.Count - Rows));

            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (Hit(agentRow, p)) CharacterSelect.Open();
            else if (Hit(nameBox, p)) { focus = Focus.Name; AudioManager.PlayUI("ui_click", 0.6f); }
            else if (Hit(outlineToggle, p)) { OutlineSettings.Toggle(); AudioManager.PlayUI("ui_click"); }
            else if (Hit(soundRow, p)) { dragging = 1; GameAudioSettings.SoundVolume = SliderValue(soundTrack, p); }
            else if (Hit(musicRow, p)) { dragging = 2; GameAudioSettings.MusicVolume = SliderValue(musicTrack, p); }
            else if (busy) { }
            else if (Hit(soloButton, p)) { AudioManager.PlayUI("ui_click"); PlaySolo(); }
            else if (mode == Mode.List) ClickList(p);
            else ClickForm(p);
        }

        // ----- The lobby column -----

        private void ClickList(Vector2 p)
        {
            if (Hit(refreshButton, p)) { AudioManager.PlayUI("ui_click"); nextRefresh = 0f; return; }
            if (Hit(hostButton, p))
            {
                AudioManager.PlayUI("ui_click");
                NetBootstrap.SaveName(nameValue);
                nameValue = NetBootstrap.LocalName;
                mode = Mode.HostForm;
                lobbyValue = (NetBootstrap.LocalName + "'S GAME");
                if (lobbyValue.Length > 20) lobbyValue = lobbyValue.Substring(0, 20);
                passValue = "";
                focus = Focus.LobbyName;
                SetStatus("", false);
                return;
            }
            for (int i = 0; i < Rows; i++)
            {
                int index = scroll + i;
                if (index >= shown.Count || !Hit(rowRects[i], p)) continue;
                AudioManager.PlayUI("ui_click");
                var e = shown[index];
                if (e.OtherVersion) SetStatus("THAT LOBBY RUNS ANOTHER VERSION OF THE GAME", true);
                else if (e.Full) SetStatus("THAT LOBBY IS FULL", true);
                else if (e.Locked)
                {
                    joinTarget = e;
                    mode = Mode.Password;
                    passValue = "";
                    focus = Focus.Password;
                    SetStatus("", false);
                }
                else Join(e, null);
                return;
            }
        }

        private void ClickForm(Vector2 p)
        {
            if (Hit(backButton, p)) { AudioManager.PlayUI("ui_click"); Back(); }
            else if (Hit(okButton, p)) { AudioManager.PlayUI("ui_click"); Confirm(); }
            else if (mode == Mode.HostForm && Hit(lobbyBox, p)) { focus = Focus.LobbyName; AudioManager.PlayUI("ui_click", 0.6f); }
            else if (mode == Mode.HostForm && Hit(lanToggle, p))
            {
                lanMode = !lanMode;
                if (lanMode && focus == Focus.Password) focus = Focus.LobbyName;
                AudioManager.PlayUI("ui_click");
                SetStatus("", false);
            }
            else if (Hit(passBox, p)) { focus = Focus.Password; AudioManager.PlayUI("ui_click", 0.6f); }
        }

        private void Back()
        {
            mode = Mode.List;
            focus = Focus.Name;
            passValue = "";
            SetStatus("", false);
            nextRefresh = 0f;
        }

        private void Confirm()
        {
            if (busy) return;
            if (mode == Mode.HostForm) HostLobby();
            else if (mode == Mode.Password) Join(joinTarget, passValue);
        }

        private async void Refresh()
        {
            if (refreshing) return;
            refreshing = true;
            nextRefresh = Time.unscaledTime + RefreshEvery;
            try
            {
                var found = await OnlineLobby.List();
                if (this == null) return;
                lobbies = found;
                listError = null;
                loadedOnce = true;
            }
            catch (Exception e)
            {
                if (this == null) return;
                listError = OnlineLobby.Explain(e);
                nextRefresh = Time.unscaledTime + RefreshEvery * 2f;
            }
            finally { refreshing = false; }
        }

        private async void HostLobby()
        {
            string lobbyName = lobbyValue.Trim().ToUpperInvariant();
            if (lobbyName.Length == 0) { SetStatus("GIVE THE LOBBY A NAME", true); return; }
            if (lanMode)
            {
                NetBootstrap.SaveName(nameValue);
                if (net.StartLan(lobbyName)) { mode = Mode.List; SetStatus("", false); }
                else SetStatus("COULD NOT START A LAN GAME", true);
                return;
            }
            if (passValue.Length > 0 && passValue.Length < OnlineLobby.MinPassword)
            {
                SetStatus($"THE PASSWORD NEEDS {OnlineLobby.MinPassword} OR MORE CHARACTERS", true);
                return;
            }
            NetBootstrap.SaveName(nameValue);
            busy = true;
            SetStatus("CREATING THE LOBBY...", false);
            try
            {
                net.Prepare();
                await OnlineLobby.Host(lobbyName, passValue);
                if (this == null) return;
                mode = Mode.List;
                SetStatus("", false);
            }
            catch (Exception e)
            {
                await OnlineLobby.Leave();
                if (this == null) return;
                SetStatus(OnlineLobby.Explain(e), true);
            }
            finally { busy = false; }
        }

        private async void Join(OnlineLobby.Entry entry, string password)
        {
            NetBootstrap.SaveName(nameValue);
            if (entry.Lan) { net.StartClient(entry.Address, entry.Port); SetStatus("", false); return; }
            busy = true;
            SetStatus("JOINING " + entry.Name + "...", false);
            try
            {
                net.Prepare();
                await OnlineLobby.Join(entry.Id, password);
                if (this == null) return;
                mode = Mode.List;
                SetStatus("", false);
            }
            catch (Exception e)
            {
                await OnlineLobby.Leave();
                if (this == null) return;
                SetStatus(OnlineLobby.Explain(e), true);
                nextRefresh = 0f; // the list may be out of date
            }
            finally { busy = false; }
        }

        // Alone, not listed anywhere. The desktop app hosts on this computer only (works offline); a browser cannot
        // host by itself, so it makes a private one-player lobby (needs the internet, like everything in a browser).
        private async void PlaySolo()
        {
            NetBootstrap.SaveName(nameValue);
            if (!BrowserSupport.IsBrowser) { net.StartSolo(); return; }
            busy = true;
            SetStatus("STARTING...", false);
            try
            {
                net.Prepare();
                NetBootstrap.MarkSolo();
                await OnlineLobby.HostSolo();
                if (this == null) return;
                SetStatus("", false);
            }
            catch (Exception e)
            {
                await OnlineLobby.Leave();
                if (this == null) return;
                SetStatus(OnlineLobby.Explain(e), true);
            }
            finally { busy = false; }
        }

        private void SetStatus(string text, bool error) { status = text; statusError = error; }

        private void DrawLobbyColumn()
        {
            listGroup.SetActive(mode == Mode.List);
            formGroup.SetActive(mode != Mode.List);
            statusText.Text = status;
            statusText.color = statusError ? Bad : Gold;

            shown.Clear();
            shown.AddRange(LanDiscovery.Games);
            shown.AddRange(lobbies);
            scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, shown.Count - Rows));
            if (mode == Mode.List)
            {
                listHeader.Text = shown.Count > Rows ? $"{shown.Count} LOBBIES, SCROLL FOR MORE" : "";
                for (int i = 0; i < Rows; i++)
                {
                    int index = scroll + i;
                    bool has = index < shown.Count;
                    rowRects[i].gameObject.SetActive(has);
                    if (!has) continue;
                    var e = shown[index];
                    bool closed = e.Full || e.OtherVersion;
                    rowBg[i].color = closed ? new Color(0.1f, 0.11f, 0.15f) : Field;
                    rowName[i].Text = e.Name;
                    rowName[i].color = closed ? Dim : Color.white;
                    rowInfo[i].Text = e.Host.Length > 0 ? "HOST: " + e.Host : "";
                    rowCount[i].Text = (e.MatchOn ? "IN MATCH  " : "") + $"{e.Players}/{e.Max}";
                    rowCount[i].color = closed ? Dim : Color.white;
                    rowTag[i].Text = e.OtherVersion ? "OTHER VERSION" : e.Full ? "FULL" : e.Locked ? "LOCKED" : e.Lan ? "LAN" : "";
                    rowTag[i].color = e.OtherVersion || e.Full ? Dim : Gold;
                }
                emptyText.Text = shown.Count > 0 ? "" : listError ?? (loadedOnce ? "NO LOBBIES YET.\nHOST ONE!" : "LOOKING FOR LOBBIES...");
                emptyText.color = listError != null ? Bad : Dim;
            }
            else
            {
                bool hosting = mode == Mode.HostForm;
                bool lan = hosting && lanMode;
                lobbyFieldGroup.SetActive(hosting);
                passGroup.SetActive(!lan);
                formTitle.Text = !hosting ? joinTarget.Name : lan ? "HOST A LAN GAME" : "HOST A LOBBY";
                formHint.GetComponent<RectTransform>().anchoredPosition = new Vector2(R, lan ? 64f : -76f); // under the last field shown
                formHint.Text = lan ? "ONLY THE DESKTOP GAME ON THIS NETWORK (SAME WI-FI)\nSEES IT. NO INTERNET NEEDED, NO PASSWORD."
                              : hosting ? $"EMPTY: ANYONE CAN JOIN. OR {OnlineLobby.MinPassword}+ CHARACTERS.\nLOCKED LOBBIES STILL SHOW IN THE LIST."
                                          + (BrowserSupport.IsBrowser ? "\nKEEP THIS TAB VISIBLE WHILE YOU HOST." : "")
                                        : "LOCKED. ASK THE HOST FOR THE PASSWORD.";
                lanTrack.GetComponent<Image>().color = lanMode ? new Color(0.3f, 0.65f, 0.3f) : new Color(0.25f, 0.27f, 0.33f);
                lanKnob.anchoredPosition = new Vector2(lanMode ? 40f : -40f, 0f);
                lanText.Text = lanMode ? "ON" : "OFF";
                lanText.GetComponent<RectTransform>().anchoredPosition = new Vector2(lanMode ? -22f : 22f, 0f);
                lanToggle.gameObject.SetActive(hosting && !BrowserSupport.IsBrowser);
                okLabel.Text = hosting ? "CREATE" : "JOIN";
            }
        }

        // ----- Building blocks -----

        private RectTransform Slider(string name, Transform parent, string label, Vector2 pos, out RectTransform track, out RectTransform fill)
        {
            var row = Box(name, parent, pos, new Vector2(760f, 56f), Color.clear);
            Text(name + "Label", row, label, 4f, PixelText.Anchor.TopLeft, Vector2.zero, Color.white)
                .GetComponent<RectTransform>().anchoredPosition = new Vector2(-130f + 14f, -16f);
            track = Box("Track", row, new Vector2(215f, 0f), new Vector2(330f, 20f), new Color(0.2f, 0.22f, 0.3f));
            fill = Box("Fill", track, Vector2.zero, new Vector2(330f, 20f), new Color(0.3f, 0.65f, 0.3f));
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchorMin = fill.anchorMax = new Vector2(0f, 0.5f);
            fill.anchoredPosition = Vector2.zero;
            return row;
        }

        private static float SliderValue(RectTransform track, Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(track, screen, null, out var local);
            return Mathf.Clamp01((local.x + track.rect.width * 0.5f) / track.rect.width);
        }

        private static bool Hit(RectTransform r, Vector2 screen) => r.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(r, screen, null);

        private RectTransform Box(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private RectTransform Button(string name, Transform parent, string label, Vector2 pos, float width = 360f)
        {
            var frame = Box(name, parent, pos, new Vector2(width, 96f), Gold);
            var inner = Box("Inner", frame, Vector2.zero, new Vector2(width - 8f, 88f), new Color(0.1f, 0.11f, 0.15f));
            Text("Label", inner, label, 5f, PixelText.Anchor.MiddleCenter, Vector2.zero, Color.white);
            return frame;
        }

        private PixelText Text(string name, Transform parent, string text, float size, PixelText.Anchor anchor, Vector2 pos, Color color, bool fillParent = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = fillParent ? new Vector2(720f, 60f) : new Vector2(900f, 140f);
            if (anchor == PixelText.Anchor.TopLeft && !fillParent) rt.sizeDelta = new Vector2(500f, 60f);
            var t = go.AddComponent<PixelText>();
            t.Configure(pixelFont, size, anchor, color, true);
            t.Text = text;
            t.raycastTarget = false;
            return t;
        }
    }
}
