using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RoomOrchestra
{
    /// <summary>
    /// The instrument's collectible card (owner, 2026-11-30: "can the collectible card look a bit fancier like a
    /// pokemon card with the instrument being highlighted in the top 1/3 of the card?"). A trading-card layout of the
    /// game's own (no other game's frame, symbols or lettering): a coloured frame with a gold trim, the name and the
    /// instrument's part in the music (Beat, Tune, Chords) on top, the instrument itself in a lit window over the top
    /// third (the level's own sky: day, dusk or night, rays behind it, a slow foil sheen), a ribbon saying what it is
    /// and where it comes from, its real history below, and the level and card number at the foot.
    /// Built from flat rounded panels and two tiny generated textures: cheap on the headset, crisp in passthrough.
    /// Faces the player when given a rotation whose +z is away from them.
    /// </summary>
    public static class StoryCard
    {
        /// <summary>The card's own size before scaling (m).</summary>
        public const float Width = 1.1f, Height = 1.5f;
        /// <summary>The history's largest letter size (m): the same on every card, smaller only if a card's text must fit.</summary>
        public const float BodySize = 0.029f;
        /// <summary>How deep the flat instrument picture is (m): a printed look, not a model popping out.</summary>
        public const float FlatDepth = 0.004f;

        /// <summary>Words on the card, already in the player's language.</summary>
        public struct Words
        {
            public string Name, Role, Ribbon, Body, Footer, Number;
        }

        public sealed class Theme
        {
            public Color Frame, Face, SkyTop, SkyBottom, Glow, Ink;
            public bool Stars;
        }

        /// <summary>Each instrument's colours: the udu's earth in daylight, the erhu's lacquer red at dusk, the handpan's
        /// steel blue at night (the levels' own times of day).</summary>
        /// <summary>How each instrument leans on its card: the handpan's notes are on its top, so it tips toward the player.</summary>
        public static Quaternion Tilt(InstrumentType instrument) =>
            instrument == InstrumentType.Handpan ? Quaternion.Euler(-60f, 0f, 0f) : Quaternion.identity;

        public static Theme For(InstrumentType instrument) => instrument switch
        {
            InstrumentType.Erhu => new Theme
            {
                Frame = new Color(0.66f, 0.19f, 0.23f), Face = new Color(0.995f, 0.93f, 0.9f),
                SkyTop = new Color(0.99f, 0.66f, 0.46f), SkyBottom = new Color(0.56f, 0.37f, 0.63f), Glow = new Color(1f, 0.88f, 0.62f), Ink = StoryArt.CardInk,
            },
            InstrumentType.Handpan => new Theme
            {
                Frame = new Color(0.19f, 0.29f, 0.5f), Face = new Color(0.92f, 0.94f, 0.99f),
                SkyTop = new Color(0.06f, 0.09f, 0.24f), SkyBottom = new Color(0.22f, 0.24f, 0.48f), Glow = new Color(0.72f, 0.86f, 1f), Ink = StoryArt.CardInk, Stars = true,
            },
            _ => new Theme
            {
                Frame = new Color(0.72f, 0.36f, 0.19f), Face = new Color(0.995f, 0.95f, 0.86f),
                SkyTop = new Color(0.56f, 0.8f, 0.98f), SkyBottom = new Color(0.62f, 0.85f, 0.5f), Glow = new Color(1f, 0.96f, 0.72f), Ink = StoryArt.CardInk,
            },
        };

        /// <summary>The card, <paramref name="scale"/> times its own size. Its content sits under the child "Front" (so
        /// buttons added to the root keep their own size).</summary>
        public static Transform Build(Transform parent, InstrumentType instrument, Words words, float scale = 1f, float bodySize = BodySize, int layer = StoryArt.Layer)
        {
            var theme = For(instrument);
            var root = new GameObject($"Card_{instrument}") { layer = layer }.transform;
            root.SetParent(parent, false);
            var front = new GameObject("Front") { layer = layer }.transform;
            front.SetParent(root, false);
            front.localScale = Vector3.one * scale;

            float w = Width, h = Height, top = h * 0.5f;
            // the frame, a soft shadow under it, the gold trim, the face
            Panel(front, "Shadow", w, h, 0.07f, new Vector3(0.012f, -0.016f, 0.006f), StoryArt.Glow(new Color(0f, 0f, 0f, 0.28f), transparent: true, queueOffset: -2, twoSided: true));
            Panel(front, "Frame", w, h, 0.07f, Vector3.zero, Flat(theme.Frame));
            Panel(front, "Trim", w - 0.045f, h - 0.045f, 0.055f, new Vector3(0f, 0f, -0.002f), Flat(StoryArt.CardGold));
            Panel(front, "Face", w - 0.075f, h - 0.075f, 0.045f, new Vector3(0f, 0f, -0.004f), Flat(theme.Face));

            // the top line: its name, and its part in the music on a pill
            var name = Text(front, words.Name, new Vector3(-0.1f, top - 0.105f, -0.012f), 0.068f, theme.Ink, w - 0.38f, TextAlignmentOptions.Left);
            name.enableAutoSizing = true; name.fontSizeMin = 0.4f; name.fontSizeMax = 0.68f;
            name.rectTransform.sizeDelta = new Vector2(w - 0.38f, 0.1f);
            Panel(front, "RolePill", 0.22f, 0.074f, 0.037f, new Vector3(w * 0.5f - 0.175f, top - 0.105f, -0.006f), Flat(theme.Frame));
            var role = Text(front, words.Role, new Vector3(w * 0.5f - 0.175f, top - 0.105f, -0.012f), 0.038f, Color.white, 0.2f, TextAlignmentOptions.Center);
            role.enableAutoSizing = true; role.fontSizeMin = 0.2f; role.fontSizeMax = 0.38f;
            role.rectTransform.sizeDelta = new Vector2(0.19f, 0.06f);

            // the window: the top third, the instrument lit in the level's own sky
            float winW = w - 0.15f, winH = h / 3f, winY = top - 0.175f - winH * 0.5f;
            Panel(front, "WindowTrim", winW + 0.026f, winH + 0.026f, 0.034f, new Vector3(0f, winY, -0.006f), Flat(StoryArt.CardGold));
            var sky = Unlit(SkyTexture(theme));
            Panel(front, "Window", winW, winH, 0.024f, new Vector3(0f, winY, -0.008f), sky);
            var sheen = Panel(front, "Foil", winW, winH, 0.024f, new Vector3(0f, winY, -0.01f), SheenMaterial());
            var library = InstrumentIconLibrary.Instance;
            var mesh = library != null ? library.MeshFor(instrument) : null;
            Transform model = null;
            if (mesh != null)
            {
                model = new GameObject("CardInstrument") { layer = layer }.transform;
                model.SetParent(front, false);
                // flat, printed on the card like a picture (owner, 2026-11-30: "make the instruments 2D on the card");
                // squashed to a sliver of depth just in front of the window, and it never turns
                // seen from its best side: the handpan tipped toward the player, its centre note and ring of dimples
                // showing (owner, 2026-11-30: "tilted down... see more of the center with the divets")
                var tilt = Tilt(instrument);
                var b = mesh.bounds;
                Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
                for (int c = 0; c < 8; c++)
                {
                    var corner = tilt * (b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                    lo = Vector3.Min(lo, corner); hi = Vector3.Max(hi, corner);
                }
                var size = hi - lo; var mid = (hi + lo) * 0.5f;
                float s = Mathf.Min(winH * 0.78f / Mathf.Max(0.01f, size.y), winW * 0.6f / Mathf.Max(0.01f, size.x));
                // the flattening sits on the outer object, after the tilt: a picture of the tipped instrument
                model.localPosition = new Vector3(0f, winY - 0.01f, -0.012f - FlatDepth * 0.5f);
                model.localScale = new Vector3(1f, 1f, FlatDepth / Mathf.Max(0.001f, size.z * s));
                var turned = new GameObject("Tilt") { layer = layer }.transform; turned.SetParent(model, false);
                turned.localPosition = -mid * s;
                turned.localRotation = tilt;
                var holder = new GameObject("Icon") { layer = layer }.transform; holder.SetParent(turned, false);
                holder.localScale = Vector3.one * s;
                holder.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = holder.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = library.Look; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // a few sparkles round it
            var sparkles = new List<Transform>();
            Vector2[] at = { new(-0.33f, 0.14f), new(0.36f, 0.1f), new(-0.27f, -0.15f), new(0.3f, -0.17f) };
            for (int i = 0; i < at.Length; i++)
                sparkles.Add(StoryArt.Star(front, new Vector3(at[i].x * winW, winY + at[i].y * winH * 1.6f, -0.012f), i % 2 == 0 ? 0.045f : 0.03f, true));

            // the ribbon: what it is and where it comes from
            float ribbonY = winY - winH * 0.5f - 0.065f;
            Panel(front, "Ribbon", w - 0.16f, 0.07f, 0.035f, new Vector3(0f, ribbonY, -0.006f), Flat(theme.Frame));
            var ribbon = Text(front, words.Ribbon, new Vector3(0f, ribbonY, -0.012f), 0.032f, Color.white, w - 0.22f, TextAlignmentOptions.Center);
            ribbon.fontStyle = FontStyles.Italic;
            ribbon.enableAutoSizing = true; ribbon.fontSizeMin = 0.18f; ribbon.fontSizeMax = 0.32f;
            ribbon.rectTransform.sizeDelta = new Vector2(w - 0.22f, 0.06f);

            // its history
            float bodyTop = ribbonY - 0.06f, bodyBottom = -top + 0.115f;
            float bodyH = bodyTop - bodyBottom;
            Panel(front, "History", w - 0.14f, bodyH, 0.03f, new Vector3(0f, (bodyTop + bodyBottom) * 0.5f, -0.006f), Flat(Color.Lerp(theme.Face, Color.white, 0.55f)));
            var body = Text(front, words.Body, new Vector3(0f, (bodyTop + bodyBottom) * 0.5f, -0.012f), bodySize, theme.Ink, w - 0.2f, TextAlignmentOptions.Top);
            body.enableAutoSizing = true; body.fontSizeMin = bodySize * 7f; body.fontSizeMax = bodySize * 10f;
            body.paragraphSpacing = 18f; // each fact its own paragraph
            body.rectTransform.sizeDelta = new Vector2(w - 0.2f, bodyH - 0.04f);

            // the foot: the level, and the card's number in the set
            var footer = Text(front, words.Footer, new Vector3(-0.08f, -top + 0.068f, -0.012f), 0.028f, theme.Ink, w - 0.32f, TextAlignmentOptions.Left);
            footer.enableAutoSizing = true; footer.fontSizeMin = 0.16f; footer.fontSizeMax = 0.28f;
            footer.rectTransform.sizeDelta = new Vector2(w - 0.32f, 0.045f);
            var number = Text(front, words.Number, new Vector3(w * 0.5f - 0.12f, -top + 0.068f, -0.012f), 0.028f, theme.Frame, 0.14f, TextAlignmentOptions.Right);
            number.fontStyle = FontStyles.Bold;

            StoryArt.SetLayer(root.gameObject, layer);
            root.gameObject.AddComponent<StoryCardMotion>().Configure(model, sheen.GetComponent<MeshRenderer>().sharedMaterial, sparkles);
            return root;
        }

        static TMP_Text Text(Transform parent, string s, Vector3 at, float size, Color c, float width, TextAlignmentOptions align)
        {
            var t = StoryArt.Words(parent, s ?? "", at, size, c, width);
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static Material Flat(Color c) => StoryArt.Glow(c, twoSided: true);

        static Material Unlit(Texture2D tex)
        {
            var m = StoryArt.Glow(Color.white, twoSided: true);
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            return m;
        }

        static Material SheenMaterial()
        {
            var m = StoryArt.Glow(Color.white, transparent: true, queueOffset: 2, twoSided: true);
            var tex = SheenTexture();
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTextureOffset = new Vector2(-1.2f, 0f);
            if (m.HasProperty("_BaseMap")) m.SetTextureOffset("_BaseMap", new Vector2(-1.2f, 0f));
            return m;
        }

        // ---------- the flat rounded panel ----------
        /// <summary>A flat rounded rectangle facing -z (toward the player), its UVs 0..1 over its box.</summary>
        public static GameObject Panel(Transform parent, string name, float w, float h, float r, Vector3 at, Material m, int seg = 6)
        {
            var go = new GameObject(name) { layer = StoryArt.Layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = RoundedRect(w, h, r, seg);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        static readonly Dictionary<(int, int, int, int), Mesh> s_Rects = new();

        public static Mesh RoundedRect(float w, float h, float r, int seg = 6)
        {
            var key = (Mathf.RoundToInt(w * 1000f), Mathf.RoundToInt(h * 1000f), Mathf.RoundToInt(r * 1000f), seg);
            if (s_Rects.TryGetValue(key, out var cached) && cached != null) return cached;
            r = Mathf.Clamp(r, 0f, Mathf.Min(w, h) * 0.5f);
            var v = new List<Vector3> { Vector3.zero };
            float hx = w * 0.5f - r, hy = h * 0.5f - r;
            Vector2[] centres = { new(hx, hy), new(-hx, hy), new(-hx, -hy), new(hx, -hy) };
            for (int c = 0; c < 4; c++)
                for (int s = 0; s <= seg; s++)
                {
                    float a = (c * 90f + s * 90f / seg) * Mathf.Deg2Rad;
                    v.Add(new Vector3(centres[c].x + Mathf.Cos(a) * r, centres[c].y + Mathf.Sin(a) * r, 0f));
                }
            int n = v.Count - 1;
            var tri = new int[n * 3];
            for (int i = 0; i < n; i++)
            {
                int a = i + 1, b = (i + 1) % n + 1;
                tri[i * 3] = 0; tri[i * 3 + 1] = b; tri[i * 3 + 2] = a; // clockwise seen from -z: faces the player
            }
            var uv = new Vector2[v.Count];
            for (int i = 0; i < v.Count; i++) uv[i] = new Vector2(v[i].x / w + 0.5f, v[i].y / h + 0.5f);
            var normals = new Vector3[v.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.back;
            var mesh = new Mesh { name = "CardPanel" };
            mesh.SetVertices(v); mesh.SetTriangles(tri, 0); mesh.uv = uv; mesh.normals = normals;
            mesh.RecalculateBounds();
            s_Rects[key] = mesh;
            return mesh;
        }

        // ---------- the window's sky and the foil ----------
        static readonly Dictionary<InstrumentType, Texture2D> s_Skies = new();

        /// <summary>The level's sky behind the instrument: a soft gradient, gentle rays from behind it, a glow where it
        /// stands, stars at night. 128 x 96 pixels, made once.</summary>
        static Texture2D SkyTexture(Theme theme)
        {
            const int W = 128, H = 96;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "CardSky" };
            var px = new Color[W * H];
            var rng = new System.Random(7);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f), v = y / (H - 1f);
                    var c = Color.Lerp(theme.SkyBottom, theme.SkyTop, Mathf.SmoothStep(0f, 1f, v));
                    float dx = (u - 0.5f) * (W / (float)H), dy = v - 0.47f;
                    float d2 = dx * dx + dy * dy;
                    float angle = Mathf.Atan2(dy, dx);
                    float ray = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(angle * 14f), 3f) * Mathf.Clamp01(1f - Mathf.Sqrt(d2) * 0.9f);
                    c = Color.Lerp(c, theme.Glow, ray * 0.16f);
                    c = Color.Lerp(c, theme.Glow, Mathf.Exp(-d2 / 0.06f) * 0.75f);
                    c.a = 1f;
                    px[y * W + x] = c;
                }
            if (theme.Stars)
                for (int i = 0; i < 40; i++)
                {
                    int x = rng.Next(2, W - 2), y = rng.Next(H / 3, H - 2);
                    float dx = (x / (W - 1f) - 0.5f) * (W / (float)H), dy = y / (H - 1f) - 0.47f;
                    if (dx * dx + dy * dy < 0.08f) continue; // not over the glow
                    px[y * W + x] = Color.Lerp(px[y * W + x], Color.white, 0.75f);
                }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        static Texture2D s_Sheen;

        /// <summary>A soft diagonal band of light, clear at the texture's edges (so, clamped, it is clear outside).</summary>
        static Texture2D SheenTexture()
        {
            if (s_Sheen != null) return s_Sheen;
            const int W = 128, H = 64;
            s_Sheen = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "CardFoil" };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f), v = y / (H - 1f);
                    float d = (u - 0.5f) + (v - 0.5f) * 0.35f;
                    float a = Mathf.Exp(-d * d / 0.004f) * 0.32f + Mathf.Exp(-(d - 0.08f) * (d - 0.08f) / 0.0008f) * 0.18f;
                    if (x == 0 || x == W - 1) a = 0f;
                    px[y * W + x] = new Color(1f, 1f, 1f, a);
                }
            s_Sheen.SetPixels(px);
            s_Sheen.Apply(false, true);
            return s_Sheen;
        }
    }

    /// <summary>The card's quiet life: the instrument stays still and flat, the sparkles twinkle softly, and a foil sheen
    /// crosses the window every few seconds (slow, never a flash). Reduced motion keeps it all still.</summary>
    public class StoryCardMotion : MonoBehaviour
    {
        public const float SheenEvery = 5f, SheenSeconds = 1.4f;

        Material m_Sheen;
        List<Transform> m_Sparkles;
        float m_Born;

        public void Configure(Transform model, Material sheen, List<Transform> sparkles)
        {
            m_Sheen = sheen; m_Sparkles = sparkles; m_Born = Time.time;
        }

        void Update()
        {
            if (CharacterFace.ReducedMotion) return;
            float t = Time.time - m_Born;
                        if (m_Sheen != null)
            {
                float phase = (t + 1f) % SheenEvery;
                float x = phase < SheenSeconds ? Mathf.Lerp(-0.75f, 0.75f, Mathf.SmoothStep(0f, 1f, phase / SheenSeconds)) : -1.2f;
                var offset = new Vector2(x, 0f);
                m_Sheen.mainTextureOffset = offset;
                if (m_Sheen.HasProperty("_BaseMap")) m_Sheen.SetTextureOffset("_BaseMap", offset);
            }
            if (m_Sparkles != null)
                for (int i = 0; i < m_Sparkles.Count; i++)
                    if (m_Sparkles[i] != null) m_Sparkles[i].localScale = Vector3.one * (0.85f + 0.15f * Mathf.Sin(t * 1.6f + i * 1.9f));
        }
    }
}
