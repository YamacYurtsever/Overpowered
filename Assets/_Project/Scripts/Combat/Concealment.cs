using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Overpowered
{
    /// <summary>
    /// Hides a character from this machine's view (sprite, held item, outline, health bar, halo, everything under it).
    /// Several things can hide someone at once (Marx's bushes, and anything else added later): it stays hidden while any reason holds.
    /// It uses forceRenderingOff, so it never fights the skills that switch their own renderers on and off.
    /// It can also draw a character see-through (you and whoever shares your bush), only while the frame renders, so
    /// no other script ever sees the changed colors.
    /// Hiding is done on each machine for itself, so it is not secure against a modified client. Accepted.
    /// </summary>
    public class Concealment : MonoBehaviour
    {
        public const int Vanish = 1, Bush = 2;
        private const float SeeThroughAlpha = 0.5f;

        private int reasons;
        private bool applied;
        private readonly List<Renderer> scan = new List<Renderer>();

        /// <summary>True while hidden on this machine.</summary>
        public bool Hidden => reasons != 0;

        /// <summary>Drawn half see-through on this machine (in a bush with the viewer).</summary>
        public bool SeeThrough { get; set; }

        public void Set(int reason, bool on)
        {
            if (on) reasons |= reason;
            else reasons &= ~reason;
        }

        // After everything else has set this frame's visuals
        private void LateUpdate()
        {
            bool hide = reasons != 0;
            if (!hide && !applied) return;
            // Every frame while hidden: things made meanwhile (a halo, a dive pool) hide too
            GetComponentsInChildren(true, scan);
            foreach (var r in scan)
                r.forceRenderingOff = hide && r.GetComponent<ConcealIgnore>() == null;
            applied = hide;
        }

        // ---------- see-through, only for the length of a render ----------

        private static readonly List<Concealment> all = new List<Concealment>();
        private static readonly List<SpriteRenderer> faded = new List<SpriteRenderer>();
        private static readonly List<Color> before = new List<Color>();
        private static readonly List<SpriteRenderer> sprites = new List<SpriteRenderer>();

        private void OnEnable() => all.Add(this);
        private void OnDisable() { all.Remove(this); SeeThrough = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            RenderPipelineManager.beginContextRendering -= Fade;
            RenderPipelineManager.endContextRendering -= Restore;
            RenderPipelineManager.beginContextRendering += Fade;
            RenderPipelineManager.endContextRendering += Restore;
        }

        private static void Fade(ScriptableRenderContext context, List<Camera> cameras)
        {
            foreach (var c in all)
            {
                if (c == null || !c.SeeThrough || c.Hidden) continue;
                c.GetComponentsInChildren(false, sprites);
                foreach (var sr in sprites)
                {
                    if (sr.GetComponent<ConcealIgnore>() != null) continue;
                    faded.Add(sr);
                    before.Add(sr.color);
                    var col = sr.color;
                    col.a *= SeeThroughAlpha;
                    sr.color = col;
                }
            }
        }

        private static void Restore(ScriptableRenderContext context, List<Camera> cameras)
        {
            for (int i = 0; i < faded.Count; i++) if (faded[i] != null) faded[i].color = before[i];
            faded.Clear();
            before.Clear();
        }
    }

    /// <summary>Marks an effect under a character that stays visible when they are hidden (a swing gives you away).</summary>
    public class ConcealIgnore : MonoBehaviour { }
}
