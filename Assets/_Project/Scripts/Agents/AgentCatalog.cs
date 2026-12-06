using System;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Every playable agent as data: its prefab, art for the select screen, skill icons and text, and stats.
    /// Lives at Resources/Agents (written by the scene builder). The choice is saved between runs.
    /// </summary>
    public class AgentCatalog : ScriptableObject
    {
        [Serializable]
        public class Agent
        {
            public string id;
            public string displayName;
            public string tagline;
            public GameObject prefab;
            public Sprite[] idle;
            public Sprite[] run;
            public Sprite[] icons = new Sprite[3];
            public string[] skillNames = new string[3];
            public string[] skillText = new string[3];
            public float health;
            public float speed;
            public Color accent = Color.white;
        }

        public Agent[] agents = new Agent[0];

        private static AgentCatalog cached;
        public static AgentCatalog Instance => cached != null ? cached : cached = Resources.Load<AgentCatalog>("Agents");

        public static int Count => Instance != null ? Instance.agents.Length : 0;
        public static Agent Get(int index) => Count == 0 ? null : Instance.agents[Mathf.Clamp(index, 0, Count - 1)];

        public static int IndexOf(string id)
        {
            for (int i = 0; i < Count; i++) if (Instance.agents[i].id == id) return i;
            return 0;
        }

        /// <summary>Raised when this machine's choice changes.</summary>
        public static event Action SelectionChanged;

        /// <summary>The agent this machine plays as (saved).</summary>
        // Read from the saved value once, then kept in memory. Two copies of the game on one computer share the saved
        // values live, so reading them every time would make one window follow the other.
        private static int selected = -1;

        public static int Selected
        {
            get
            {
                if (selected < 0) selected = PlayerPrefs.GetInt("agent", 0);
                return Mathf.Clamp(selected, 0, Mathf.Max(0, Count - 1));
            }
            set { selected = value; PlayerPrefs.SetInt("agent", value); SelectionChanged?.Invoke(); }
        }
    }

    /// <summary>A player component that fills the agent panel in the bottom-left corner of the HUD.</summary>
    public interface IHudInfo
    {
        string HudText { get; }
    }

    /// <summary>A player component that lists the agent's numbers for the stats panel (Tab).</summary>
    public interface IStatsInfo
    {
        string StatsText { get; }
    }

    /// <summary>Server: called on each player's components when a match starts.</summary>
    public interface IMatchReset
    {
        void ResetForMatch();
    }
}
