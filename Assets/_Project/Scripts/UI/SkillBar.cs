using System;
using UnityEngine;
using UnityEngine.UI;

namespace Overpowered
{
    /// <summary>
    /// Bottom-of-screen row of skill slots: icon, key, and a cooldown overlay that drains as the skill recharges.
    /// The UI is built at runtime from the slot list. A slot with no source (a skill not built yet) shows dimmed.
    /// </summary>
    public class SkillBar : MonoBehaviour
    {
        [Serializable]
        public class Slot
        {
            public string key;
            public Sprite icon;
            public MonoBehaviour source; // must implement ISkillCooldown, may be empty
        }

        [SerializeField] private Slot[] slots;
        [SerializeField] private Sprite whitePixel;
        [SerializeField] private Texture2D pixelFont;
        [SerializeField] private float slotSize = 112f;
        [SerializeField] private float spacing = 22f;
        [SerializeField] private float bottomMargin = 46f;

        private class View
        {
            public ISkillCooldown source;
            public ISkillAvailable available;
            public ISkillCharges charges;
            public ISkillIcon iconSource;
            public Sprite baseIcon;
            public PixelText count;
            public Image frame;
            public Image icon;
            public Image overlay;
            public PixelText time;
            public bool wasCooling;
            public float pulse;
        }

        private View[] views;
        private Health ownerHealth;
        private StatusEffects ownerStatus;

        private static readonly Color ReadyFrame = new Color(0.74f, 0.76f, 0.80f);
        private static readonly Color CoolingFrame = new Color(0.30f, 0.30f, 0.36f);

        /// <summary>Points the slots at a player's skills (called when the local player spawns).</summary>
        public void Bind(Sprite[] icons, params MonoBehaviour[] sources)
        {
            if (views == null) return;
            var first = sources.Length > 0 ? sources[0] : null;
            ownerHealth = first != null ? first.GetComponent<Health>() : null;
            ownerStatus = first != null ? first.GetComponent<StatusEffects>() : null;
            for (int i = 0; i < views.Length; i++)
            {
                views[i].source = i < sources.Length ? sources[i] as ISkillCooldown : null;
                views[i].available = i < sources.Length ? sources[i] as ISkillAvailable : null;
                views[i].charges = i < sources.Length ? sources[i] as ISkillCharges : null;
                views[i].iconSource = i < sources.Length ? sources[i] as ISkillIcon : null;
                views[i].count.Text = "";
                if (icons != null && i < icons.Length && icons[i] != null) views[i].icon.sprite = icons[i];
                views[i].baseIcon = views[i].icon.sprite;
                views[i].icon.color = views[i].source != null ? Color.white : new Color(1f, 1f, 1f, 0.35f);
            }
        }

        private void Awake()
        {
            if (slots == null || slots.Length == 0) return; // nothing configured yet

            var bar = new GameObject("Skill Bar", typeof(RectTransform)).GetComponent<RectTransform>();
            bar.SetParent(transform, false);
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            float width = slots.Length * slotSize + (slots.Length - 1) * spacing;
            bar.sizeDelta = new Vector2(width, slotSize);
            bar.anchoredPosition = new Vector2(0f, bottomMargin);

            views = new View[slots.Length];
            for (int i = 0; i < slots.Length; i++)
                views[i] = Build(bar, slots[i], i * (slotSize + spacing));
        }

        private View Build(RectTransform parent, Slot slot, float x)
        {
            var v = new View { source = slot.source as ISkillCooldown };

            var root = NewRect("Slot", parent, new Vector2(slotSize, slotSize));
            root.anchorMin = root.anchorMax = new Vector2(0f, 0f);
            root.pivot = Vector2.zero;
            root.anchoredPosition = new Vector2(x, 0f);

            v.frame = NewImage("Frame", root, Vector2.zero, whitePixel, ReadyFrame);
            Stretch(v.frame.rectTransform, 0f);
            var back = NewImage("Back", root, Vector2.zero, whitePixel, new Color(0.1f, 0.11f, 0.15f, 0.95f));
            Stretch(back.rectTransform, 4f);

            v.icon = NewImage("Icon", root, Vector2.zero, slot.icon, Color.white);
            Stretch(v.icon.rectTransform, 16f);
            v.icon.preserveAspect = true;

            v.overlay = NewImage("Cooldown", root, Vector2.zero, whitePixel, new Color(0f, 0f, 0f, 0.65f));
            Stretch(v.overlay.rectTransform, 4f);
            v.overlay.type = Image.Type.Filled;
            v.overlay.fillMethod = Image.FillMethod.Vertical;
            v.overlay.fillOrigin = (int)Image.OriginVertical.Top;
            v.overlay.fillAmount = 0f;

            v.time = NewText("Time", root, 5f, PixelText.Anchor.MiddleCenter, Color.white);
            Stretch(v.time.rectTransform, 0f);

            // Charges left, in the top-right corner (only for skills with charges)
            v.count = NewText("Charges", root, 4f, PixelText.Anchor.TopRight, new Color(1f, 0.9f, 0.45f));
            Stretch(v.count.rectTransform, 9f);

            // Key label sits under the slot so it never covers the icon
            var key = NewText("Key", root, 3f, PixelText.Anchor.TopCenter, Color.white);
            key.Text = slot.key;
            var krt = key.rectTransform;
            krt.anchorMin = new Vector2(0f, 0f);
            krt.anchorMax = new Vector2(1f, 0f);
            krt.pivot = new Vector2(0.5f, 1f);
            krt.anchoredPosition = new Vector2(0f, -6f);
            krt.sizeDelta = new Vector2(0f, 30f);

            if (v.source == null)
            {
                v.icon.color = new Color(1f, 1f, 1f, 0.35f);
                v.frame.color = CoolingFrame;
            }
            return v;
        }

        private void Update()
        {
            if (views == null) return;
            // Nothing can be used while dead or stunned
            bool canAct = (ownerHealth == null || !ownerHealth.IsDead) && (ownerStatus == null || !ownerStatus.NoAbilities);
            foreach (var v in views)
            {
                if (v.source == null) continue;

                if (v.iconSource != null)
                {
                    var want = v.iconSource.Icon != null ? v.iconSource.Icon : v.baseIcon;
                    if (v.icon.sprite != want) v.icon.sprite = want;
                }

                float remaining = v.source.CooldownRemaining;
                float duration = Mathf.Max(0.0001f, v.source.CooldownDuration);
                bool cooling = remaining > 0.001f;
                bool blocked = !canAct || (v.available != null && !v.available.Available); // e.g. no cards to recall
                // A skill with charges left stays usable while the next one recharges
                bool hasCharge = v.charges != null && v.charges.Charges > 0;
                bool dark = (cooling && !hasCharge) || blocked;

                // Unusable reads like a full cooldown with no timer; a recharge behind usable charges is drawn lighter
                v.overlay.fillAmount = cooling ? Mathf.Clamp01(remaining / duration) : blocked ? 1f : 0f;
                v.overlay.color = new Color(0f, 0f, 0f, cooling && hasCharge && !blocked ? 0.35f : 0.65f);
                v.time.Text = remaining >= 0.1f ? (remaining >= 10f ? remaining.ToString("0") : remaining.ToString("0.0")) : "";
                v.icon.color = dark ? new Color(1f, 1f, 1f, 0.6f) : Color.white;

                if (v.charges != null) v.count.Text = v.charges.Charges.ToString();

                if (v.wasCooling && !dark) v.pulse = 1f; // flash when the skill comes back
                v.wasCooling = dark;
                v.pulse = Mathf.MoveTowards(v.pulse, 0f, Time.deltaTime * 4f);

                Color baseFrame = dark ? CoolingFrame : ReadyFrame;
                v.frame.color = Color.Lerp(baseFrame, Color.white, v.pulse);
            }
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            return rt;
        }

        private static Image NewImage(string name, Transform parent, Vector2 size, Sprite sprite, Color color)
        {
            var rt = NewRect(name, parent, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private PixelText NewText(string name, Transform parent, float pixelSize, PixelText.Anchor anchor, Color color)
        {
            var rt = NewRect(name, parent, Vector2.zero);
            var t = rt.gameObject.AddComponent<PixelText>();
            t.Configure(pixelFont, pixelSize, anchor, color, true);
            t.raycastTarget = false;
            return t;
        }

        private static void Stretch(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }
    }
}
