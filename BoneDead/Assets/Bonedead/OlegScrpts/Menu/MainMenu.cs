using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Bonedead
{
    /// The main menu scene: Play (IP / port, Host or Join, then the level loads), Hardmode (not yet),
    /// Settings (volume sliders) and Exit. The layout is a normal UGUI canvas in Assets/Scenes/MainMenu.unity.
    public class MainMenu : MonoBehaviour
    {
        [SerializeField] GameObject mainPanel, playPanel, settingsPanel;
        [SerializeField] Button play, hardmode, settings, exit, host, join, playBack, settingsBack;
        [SerializeField] InputField address, port;
        [SerializeField] Slider master, effects;
        [SerializeField] Text status;

        void Awake()
        {
            MenuLaunch.Active = true;
            bool firstShow = !MenuLaunch.ArgsUsed;
            // Test / LAN shortcut: "-host" or "-join IP" on the command line skips the menu once.
            var args = System.Environment.GetCommandLineArgs();
            if (!MenuLaunch.ArgsUsed && (System.Array.IndexOf(args, "-host") >= 0 || System.Array.IndexOf(args, "-join") >= 0))
            {
                MenuLaunch.ArgsUsed = true;
                UnityEngine.SceneManagement.SceneManager.LoadScene(MenuLaunch.LevelScene);
                return;
            }
            MenuLaunch.ArgsUsed = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            address.text = PlayerPrefs.GetString("HostAddress", MenuLaunch.Address);
            port.text = PlayerPrefs.GetString("HostPort", MenuLaunch.Port);
            master.value = GameSettings.MasterVolume;
            effects.value = GameSettings.EffectsVolume;
            master.onValueChanged.AddListener(v => GameSettings.MasterVolume = v);
            effects.onValueChanged.AddListener(v => GameSettings.EffectsVolume = v);

            hardmode.interactable = false; // not in the game yet
            play.onClick.AddListener(() => Show(playPanel));
            settings.onClick.AddListener(() => Show(settingsPanel));
            exit.onClick.AddListener(Quit);
            playBack.onClick.AddListener(() => Show(mainPanel));
            settingsBack.onClick.AddListener(() => { PlayerPrefs.Save(); Show(mainPanel); });
            host.onClick.AddListener(() => Launch(MenuLaunch.Mode.Host));
            join.onClick.AddListener(() => Launch(MenuLaunch.Mode.Join));

            // Back from a session that ended (disconnect, exit to menu): the reason under the menu.
            status.text = MenuLaunch.Status;
            Show(mainPanel);
            Debug.Log($"[Bonedead] Main menu shown{(string.IsNullOrEmpty(MenuLaunch.Status) ? "" : $" ({MenuLaunch.Status})")}");

            int i = System.Array.IndexOf(args, "-menuPress");
            if (firstShow && i >= 0 && i + 1 < args.Length) StartCoroutine(PressAll(args[i + 1].Split(',')));
        }

        // Test aid: "-menuPress Settings,Back,Play,Host" clicks those buttons (by name, in the open panel) 1.5 s apart.
        System.Collections.IEnumerator PressAll(string[] names)
        {
            foreach (var name in names)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                var target = System.Array.Find(FindObjectsByType<Button>(), b => b.name == name && b.gameObject.activeInHierarchy);
                Debug.Log($"[Bonedead] Menu press {name}: {(target == null ? "not found" : target.IsInteractable() ? "pressed" : "disabled")}");
                if (target != null) ExecuteEvents.Execute(target.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            }
        }

        void Show(GameObject panel)
        {
            Debug.Log($"[Bonedead] Menu panel {panel.name}");
            mainPanel.SetActive(panel == mainPanel);
            playPanel.SetActive(panel == playPanel);
            settingsPanel.SetActive(panel == settingsPanel);
        }

        void Launch(MenuLaunch.Mode mode)
        {
            PlayerPrefs.SetString("HostAddress", address.text);
            PlayerPrefs.SetString("HostPort", port.text);
            PlayerPrefs.Save();
            Debug.Log($"[Bonedead] Menu: {mode} {address.text}:{port.text}");
            MenuLaunch.Start(mode, address.text, port.text);
        }

        static void Quit()
        {
            Debug.Log("[Bonedead] Menu: Exit");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
