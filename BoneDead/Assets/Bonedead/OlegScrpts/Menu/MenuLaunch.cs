using UnityEngine.SceneManagement;

namespace Bonedead
{
    /// What the main menu asked the level to do, and the way back. Static: survives the scene load.
    public static class MenuLaunch
    {
        public const string MenuScene = "MainMenu", LevelScene = "MapBuidTest";
        public enum Mode { None, Host, Join }

        /// The game went through the main menu: a finished session returns there instead of the old in-level menu.
        public static bool Active;
        /// Command-line -host / -join were already passed on to the level once.
        public static bool ArgsUsed;
        public static Mode Pending;
        public static string Address = "127.0.0.1", Port = "7777";
        /// Why the last session ended, shown in the menu.
        public static string Status = "";

        public static void Start(Mode mode, string address, string port)
        {
            Pending = mode;
            Address = address.Trim();
            Port = port.Trim();
            Status = "";
            SceneManager.LoadScene(LevelScene);
        }
    }
}
