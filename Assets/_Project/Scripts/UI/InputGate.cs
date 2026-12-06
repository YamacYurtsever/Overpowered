using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Whether gameplay may read the mouse and keyboard. Closed while the menu or the agent picker is open, and a
    /// mouse press that started on a menu (HOST, an agent card) stays swallowed until it is released, so it does
    /// not fire a skill in the game behind it.
    /// </summary>
    public static class InputGate
    {
        private static bool waitForRelease;

        public static bool MenuOpen => MenuScreen.Showing || CharacterSelect.IsOpen || CharacterSelect.ClosedThisFrame;

        public static bool Blocked
        {
            get
            {
                var m = Mouse.current;
                bool pressed = m != null && (m.leftButton.isPressed || m.rightButton.isPressed);
                if (MenuOpen) { if (pressed) waitForRelease = true; return true; }
                if (waitForRelease && !pressed) waitForRelease = false;
                return waitForRelease;
            }
        }

        /// <summary>A menu calls this when it takes a click, so the press does not reach the game once the menu is gone.</summary>
        public static void SwallowClick() => waitForRelease = true;
    }
}
