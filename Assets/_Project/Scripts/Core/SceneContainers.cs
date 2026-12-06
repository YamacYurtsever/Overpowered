using UnityEngine;

namespace Overpowered
{
    /// <summary>Named parent objects for things spawned at runtime, so the hierarchy stays grouped.</summary>
    public static class SceneContainers
    {
        private static Transform projectiles;
        private static Transform groundCards;
        private static Transform fx;

        public static Transform Projectiles => Get(ref projectiles, "Projectiles");
        public static Transform GroundCards => Get(ref groundCards, "Ground Cards");
        public static Transform Fx => Get(ref fx, "Effects");

        private static Transform Get(ref Transform cache, string name)
        {
            if (cache == null) cache = new GameObject(name).transform; // also recreates after a scene reload
            return cache;
        }
    }
}
