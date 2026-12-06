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
        [SerializeField] private Texture2D pixelFont;

        private NetBootstrap net;
        private GameObject root;
        private PixelText nameText, addressText, hint, connecting;
        private RectTransform nameBox, addressBox, hostButton, joinButton, outlineToggle;
        private PixelText outlineText;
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
            rt.sizeDelta = new Vector2(1000f, 880f);
            Box("Backdrop", rt, Vector2.zero, new Vector2(4000f, 2400f), new Color(0.03f, 0.04f, 0.06f, 0.9f));
            Box("Panel", rt, Vector2.zero, rt.sizeDelta, Panel);
            Box("Frame", rt, new Vector2(0f, 437f), new Vector2(1000f, 6f), Gold);

            Text("Title", rt, "OVERPOWERED", 12f, PixelText.Anchor.MiddleCenter, new Vector2(0f, 255f), Gold);
            Text("Sub", rt, "LAST BAG STANDING", 4f, PixelText.Anchor.MiddleCenter, new Vector2(0f, 175f), Color.white);

            Text("NameLabel", rt, "NAME", 4f, PixelText.Anchor.TopLeft, new Vector2(-130f, 85f), Color.white);
            nameBox = Box("NameBox", rt, new Vector2(0f, 35f), new Vector2(760f, 80f), Field);
            nameText = Text("NameText", nameBox, "", 5f, PixelText.Anchor.TopLeft, new Vector2(0f, -13f), Color.white, true);

            Text("AddressLabel", rt, "JOIN ADDRESS", 4f, PixelText.Anchor.TopLeft, new Vector2(-130f, -100f), Color.white);
            addressBox = Box("AddressBox", rt, new Vector2(0f, -150f), new Vector2(760f, 80f), Field);
            addressText = Text("AddressText", addressBox, "", 5f, PixelText.Anchor.TopLeft, new Vector2(0f, -13f), Color.white, true);

            // Outline on/off: a button of its own under Host and Join
            outlineToggle = Box("OutlineToggle", rt, new Vector2(0f, -375f), new Vector2(560f, 72f), new Color(0.74f, 0.76f, 0.80f));
            var toggleInner = Box("Inner", outlineToggle, Vector2.zero, new Vector2(552f, 64f), new Color(0.1f, 0.11f, 0.15f));
            outlineText = Text("Label", toggleInner, "", 4f, PixelText.Anchor.MiddleCenter, Vector2.zero, Color.white);
            hostButton = Button("Host", rt, "HOST", new Vector2(-195f, -270f));
            joinButton = Button("Join", rt, "JOIN", new Vector2(195f, -270f));

            hint = Text("Hint", rt, "ENTER STARTS THE MATCH  -  ESC LEAVES", 3f, PixelText.Anchor.MiddleCenter, new Vector2(0f, -432f), new Color(0.7f, 0.74f, 0.82f));
            connecting = Text("Connecting", transform, "", 8f, PixelText.Anchor.MiddleCenter, Vector2.zero, Gold);

            if (Keyboard.current != null) Keyboard.current.onTextInput += OnText;
        }

        private void OnDestroy()
        {
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
        }

        private void OnText(char c)
        {
            if (root == null || !root.activeSelf) return;
            ref string field = ref (focus == 0 ? ref nameValue : ref addressValue);
            if (c == '\b' || c == (char)127) { if (field.Length > 0) field = field.Substring(0, field.Length - 1); }
            else if (c == '\t') focus = 1 - focus;
            else if (c >= 32 && c < 127 && field.Length < (focus == 0 ? 12 : 40)) field += c;
        }

        private void Update()
        {
            var nm = NetworkManager.Singleton;
            bool online = nm != null && nm.IsListening;
            if (root != null) root.SetActive(!online);
            // A client that is still connecting sees a message instead of the menu
            connecting.Text = online && !nm.IsServer && !nm.IsConnectedClient ? "CONNECTING...\nESC TO CANCEL" : "";
            if (online || root == null) return;

            bool caret = Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f;
            nameText.Text = nameValue + (focus == 0 && caret ? "_" : "");
            addressText.Text = addressValue + (focus == 1 && caret ? "_" : "");
            outlineText.Text = "COLOR OUTLINES: " + (OutlineSettings.Enabled ? "ON" : "OFF");
            outlineText.color = OutlineSettings.Enabled ? new Color(0.55f, 0.9f, 0.45f) : new Color(0.7f, 0.7f, 0.75f);
            nameBox.GetComponent<Image>().color = focus == 0 ? new Color(0.2f, 0.23f, 0.31f) : Field;
            addressBox.GetComponent<Image>().color = focus == 1 ? new Color(0.2f, 0.23f, 0.31f) : Field;

            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            Vector2 p = mouse.position.ReadValue();
            if (Hit(nameBox, p)) focus = 0;
            else if (Hit(addressBox, p)) focus = 1;
            else if (Hit(outlineToggle, p)) OutlineSettings.Toggle();
            else if (Hit(hostButton, p)) { NetBootstrap.SaveName(nameValue); net.StartHost(); }
            else if (Hit(joinButton, p)) { NetBootstrap.SaveName(nameValue); net.StartClient(addressValue.Trim()); }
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
