using UnityEngine;
using UnityEngine.UI;

namespace Overpowered
{
    /// <summary>
    /// Text drawn from a 5x7 pixel-font atlas with no smoothing, so it stays crisp next to the pixel art.
    /// Lowercase is shown as uppercase. The atlas is a 16-column grid of 6x8 cells starting at ASCII 32.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class PixelText : MaskableGraphic
    {
        public enum Anchor { TopLeft, TopCenter, MiddleCenter, TopRight }

        [SerializeField] private Texture2D atlas;
        [SerializeField, TextArea] private string text = "";
        [SerializeField] private float pixelSize = 3f;
        [SerializeField] private Anchor anchor = Anchor.TopLeft;
        [SerializeField] private bool shadow = true;

        private const int Columns = 16, CellW = 6, CellH = 8, GlyphW = 5, GlyphH = 7;

        public override Texture mainTexture => atlas;

        public string Text
        {
            get => text;
            set { if (text == value) return; text = value; SetVerticesDirty(); }
        }

        public void Configure(Texture2D fontAtlas, float pixel, Anchor a, Color tint, bool drawShadow)
        {
            atlas = fontAtlas; pixelSize = pixel; anchor = a; color = tint; shadow = drawShadow;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (atlas == null || string.IsNullOrEmpty(text)) return;

            string[] lines = text.Split('\n');
            float lineH = (CellH + 2) * pixelSize; // two blank font pixels between lines
            float totalH = lines.Length * lineH - 3f * pixelSize;
            Rect r = GetPixelAdjustedRect();

            float top = anchor == Anchor.MiddleCenter ? r.center.y + totalH * 0.5f : r.yMax;
            Vector2 sh = new Vector2(pixelSize, -pixelSize);

            var parsed = new System.Collections.Generic.List<(char ch, Color32 col)>[lines.Length];
            for (int li = 0; li < lines.Length; li++) parsed[li] = Parse(lines[li]);

            for (int pass = shadow ? 0 : 1; pass < 2; pass++)
            {
                Vector2 off = pass == 0 ? sh : Vector2.zero;

                for (int li = 0; li < lines.Length; li++)
                {
                    var glyphs = parsed[li];
                    float width = glyphs.Count * CellW * pixelSize - pixelSize;
                    float x = anchor == Anchor.TopLeft ? r.xMin : anchor == Anchor.TopRight ? r.xMax - width : r.center.x - width * 0.5f;
                    float yTop = top - li * lineH;

                    foreach (var (raw, col) in glyphs)
                    {
                        char ch = char.ToUpperInvariant(raw);
                        int index = ch - 32;
                        Color32 c = pass == 0 ? new Color32(0, 0, 0, (byte)(col.a * 200f / 255f)) : col;
                        if (ch != ' ' && index >= 0 && index < 96)
                            AddGlyph(vh, index, x + off.x, yTop + off.y, c);
                        x += CellW * pixelSize;
                    }
                }
            }
        }

        // Text may switch color inline: "[#ff8800]orange[/] normal"
        private System.Collections.Generic.List<(char, Color32)> Parse(string line)
        {
            var list = new System.Collections.Generic.List<(char, Color32)>(line.Length);
            Color32 current = color;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '[')
                {
                    int end = line.IndexOf(']', i);
                    if (end > i)
                    {
                        string tag = line.Substring(i + 1, end - i - 1);
                        if (tag == "/") { current = color; i = end; continue; }
                        if (tag.Length == 7 && tag[0] == '#' && ColorUtility.TryParseHtmlString(tag, out var parsedColor))
                        {
                            parsedColor.a = color.a;
                            current = parsedColor;
                            i = end;
                            continue;
                        }
                    }
                }
                list.Add((line[i], current));
            }
            return list;
        }

        private void AddGlyph(VertexHelper vh, int index, float x, float yTop, Color32 c)
        {
            float aw = atlas.width, ah = atlas.height;
            float gx = (index % Columns) * CellW, gy = (index / Columns) * CellH;
            float u0 = gx / aw, u1 = (gx + GlyphW) / aw;
            float v1 = 1f - gy / ah, v0 = 1f - (gy + GlyphH) / ah;
            float w = GlyphW * pixelSize, h = GlyphH * pixelSize;

            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x, yTop - h), c, new Vector2(u0, v0));
            vh.AddVert(new Vector3(x, yTop), c, new Vector2(u0, v1));
            vh.AddVert(new Vector3(x + w, yTop), c, new Vector2(u1, v1));
            vh.AddVert(new Vector3(x + w, yTop - h), c, new Vector2(u1, v0));
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
