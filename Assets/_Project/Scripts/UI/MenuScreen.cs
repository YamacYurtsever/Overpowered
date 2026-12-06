using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Unity.Netcode;

namespace Overpowered
{
    /// <summary>
    /// The start screen: a name, an address, and Host / Join buttons, in the pixel font.
    /// Click a field to type in it (Tab switches). Hidden once a connection starts.
    /// </summary>
    public class MenuScreen : MonoBehaviour
    {
        /// <summary>True while the start menu is on screen (gameplay input is off).</summary>
        public static bool Showing { get; private set; }

        [SerializeField] private Texture2D pixelFont;

        private NetBootstrap net;
        private GameObject root;
        private PixelText nameText, addressText, connecting;
        private RectTransform nameBox, addressBox, hostButton, joinButton, outlineToggle;
        private PixelText outlineText;
        private RectTransform soundRow, musicRow, soundTrack, musicTrack, soundFill, musicFill;
        private int dragging; // 0 none, 1 sound, 2 music
        private RectTransform agentRow;
        private Image agentPortrait;
        private PixelText agentName, agentTag;
        private RectTransform nameFrame, addressFrame, switchTrack, switchKnob;
        private Image outlineRowBg;
        private string nameValue, addressValue = "127.0.0.1";
        private int focus; // 0 name, 1 address
        private static readonly Color Panel = new Color(0.06f, 0.07f, 0.1f, 0.94f);
        private static readonly Color Field = new Color(0.14f, 0.16f, 0.22f);
        private static readonly Color Gold = new Color(0.95f, 0.85f, 0.35f);

        private void Start()
        {
            net = FindAnyObjectByType<NetBootstrap>();
            nameValue = NetBootstrap.SavedName;

            root = new GameObject("Menu", typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(920f, 1010f);
            Box("Backdrop", rt, Vector2.zero, new Vector2(4000f, 2400f), new Color(0.03f, 0.04f, 0.06f, 0.9f));
            Box("Panel", rt, Vector2.zero, rt.sizeDelta, Panel);
            Box("TopBar", rt, new Vector2(0f, 502f), new Vector2(920f, 6f), Gold);
            Box("BottomBar", rt, new Vector2(0f, -502f), new Vector2(920f, 6f), new Color(0.2f, 0.22f, 0.3f));

            Text("Title", rt, "OVERPOWERED", 12f, PixelText.Anchor.MiddleCenter, new Vector2(0f, 405f), Gold);

            Text("NameLabel", rt, "NAME", 4f, PixelText.Anchor.TopLeft, new Vector2(-130f, 101f), new Color(0.7f, 0.74f, 0.82f));
            nameFrame = Box("NameFrame", rt, new Vector2(0f, 55f), new Vector2(768f, 84f), Color.clear);
            nameBox = Box("NameBox", rt, new Vector2(0f, 55f), new Vector2(760f, 76f), Field);
            nameText = Text("NameText", nameBox, "", 5f, PixelText.Anchor.TopLeft, new Vector2(0f, -11f), Color.white, true);

            Text("AddressLabel", rt, "JOIN ADDRESS", 4f, PixelText.Anchor.TopLeft, new Vector2(-130f, -49f), new Color(0.7f, 0.74f, 0.82f));
            addressFrame = Box("AddressFrame", rt, new Vector2(0f, -95f), new Vector2(768f, 84f), Color.clear);
            addressBox = Box("AddressBox", rt, new Vector2(0f, -95f), new Vector2(760f, 76f), Field);
            addressText = Text("AddressText", addressBox, "", 5f, PixelText.Anchor.TopLeft, new Vector2(0f, -11f), Color.white, true);

            // Agent row: portrait, name and tagline. Click it to open the picker.
            agentRow = Box("AgentRow", rt, new Vector2(0f, 245f), new Vector2(768f, 150f), new Color(0.24f, 0.26f, 0.33f));
            var agentInner = Box("Inner", agentRow, Vector2.zero, new Vector2(760f, 142f), Field);
            agentPortrait = Box("Portrait", agentInner, new Vector2(-305f, 0f), new Vector2(120f, 120f), Color.white).GetComponent<Image>();
            agentPortrait.preserveAspect = true;
            Text("AgentLabel", agentInner, "AGENT", 3f, PixelText.Anchor.TopLeft, new Vector2(25f, 34f), new Color(0.7f, 0.74f, 0.82f));
            agentName = Text("AgentName", agentInner, "", 5f, PixelText.Anchor.TopLeft, new Vector2(25f, 2f), Color.white);
            agentTag = Text("AgentTag", agentInner, "", 3f, PixelText.Anchor.TopLeft, new Vector2(25f, -50f), new Color(0.62f, 0.66f, 0.74f));
            Text("Change", agentInner, "CHANGE", 3.5f, PixelText.Anchor.MiddleCenter, new Vector2(300f, 0f), Gold)
                .GetComponent<RectTransform>().sizeDelta = new Vector2(160f, 40f);

            hostButton = Button("Host", rt, "HOST", new Vector2(-195f, -210f));
            joinButton = Button("Join", rt, "JOIN", new Vector2(195f, -210f));

            // Option row: label on the left, a switch on the right. The whole row is clickable.
            outlineToggle = Box("OutlineRow", rt, new Vector2(0f, -310f), new Vector2(760f, 64f), Color.clear);
            outlineRowBg = outlineToggle.GetComponent<Image>();
            Text("OutlineLabel", outlineToggle, "COLOR OUTLINES", 4f, PixelText.Anchor.TopLeft, new Vector2(-130f, -14f), Color.white)
                .GetComponent<RectTransform>().anchoredPosition = new Vector2(-130f + 14f, -16f);
            switchTrack = Box("Track", outlineToggle, new Vector2(290f, 0f), new Vector2(128f, 48f), Color.gray);
            switchKnob = Box("Knob", switchTrack, Vector2.zero, new Vector2(36f, 36f), Color.white);
            outlineText = Text("OnOff", switchTrack, "", 3f, PixelText.Anchor.MiddleCenter, Vector2.zero, Color.white);

            // Volume sliders: a label on the left, a bar on the right. Click or drag the bar.
            soundRow = Slider("SoundRow", rt, "SOUND", new Vector2(0f, -390f), out soundTrack, out soundFill);
            musicRow = Slider("MusicRow", rt, "MUSIC", new Vector2(0f, -460f), out musicTrack, out musicFill);
            connecting = Text("Connecting", transform, "", 8f, PixelText.Anchor.MiddleCenter, Vector2.zero, Gold);

            if (Keyboard.current != null) Keyboard.current.onTextInput += OnText;
        }

        private void OnDestroy()
        {
            Showing = false;
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
        }

        private void OnText(char c)
        {
            if (root == null || !root.activeSelf || CharacterSelect.IsOpen) return;
            ref string field = ref (focus == 0 ? ref nameValue : ref addressValue);
            if (c == '\b' || c == (char)127) { if (field.Length > 0) field = field.Substring(0, field.Length - 1); }
            else if (c == '\t') focus = 1 - focus;
            else if (c >= 32 && c < 127 && field.Length < (focus == 0 ? 12 : 40)) { field += c; AudioManager.PlayUI("type", 0.5f); }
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
            if (CharacterSelect.IsOpen || CharacterSelect.ClosedThisFrame) return;

            bool caret = Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f;
            nameText.Text = nameValue + (focus == 0 && caret ? "_" : "");
            addressText.Text = addressValue + (focus == 1 && caret ? "_" : "");
            bool on = OutlineSettings.Enabled;
            switchTrack.GetComponent<Image>().color = on ? new Color(0.3f, 0.65f, 0.3f) : new Color(0.25f, 0.27f, 0.33f);
            switchKnob.anchoredPosition = new Vector2(on ? 40f : -40f, 0f);
            outlineText.Text = on ? "ON" : "OFF";
            outlineText.GetComponent<RectTransform>().anchoredPosition = new Vector2(on ? -22f : 22f, 0f);
            outlineText.color = on ? Color.white : new Color(0.65f, 0.67f, 0.72f);

            nameBox.GetComponent<Image>().color = focus == 0 ? new Color(0.2f, 0.23f, 0.31f) : Field;
            addressBox.GetComponent<Image>().color = focus == 1 ? new Color(0.2f, 0.23f, 0.31f) : Field;

            // Slider fills follow the saved volumes
            soundFill.sizeDelta = new Vector2(soundTrack.rect.width * GameAudioSettings.SoundVolume, soundTrack.rect.height);
            musicFill.sizeDelta = new Vector2(musicTrack.rect.width * GameAudioSettings.MusicVolume, musicTrack.rect.height);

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

            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (Hit(agentRow, p)) CharacterSelect.Open();
            else if (Hit(nameBox, p)) { focus = 0; AudioManager.PlayUI("ui_click", 0.6f); }
            else if (Hit(addressBox, p)) { focus = 1; AudioManager.PlayUI("ui_click", 0.6f); }
            else if (Hit(outlineToggle, p)) { OutlineSettings.Toggle(); AudioManager.PlayUI("ui_click"); }
            else if (Hit(soundRow, p)) { dragging = 1; GameAudioSettings.SoundVolume = SliderValue(soundTrack, p); }
            else if (Hit(musicRow, p)) { dragging = 2; GameAudioSettings.MusicVolume = SliderValue(musicTrack, p); }
            else if (Hit(hostButton, p)) { AudioManager.PlayUI("ui_click"); NetBootstrap.SaveName(nameValue); net.StartHost(); }
            else if (Hit(joinButton, p)) { AudioManager.PlayUI("ui_click"); NetBootstrap.SaveName(nameValue); net.StartClient(addressValue.Trim()); }
        }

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

        private static bool Hit(RectTransform r, Vector2 screen) => RectTransformUtility.RectangleContainsScreenPoint(r, screen, null);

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

        private RectTransform Button(string name, Transform parent, string label, Vector2 pos)
        {
            var frame = Box(name, parent, pos, new Vector2(360f, 96f), Gold);
            var inner = Box("Inner", frame, Vector2.zero, new Vector2(352f, 88f), new Color(0.1f, 0.11f, 0.15f));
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
