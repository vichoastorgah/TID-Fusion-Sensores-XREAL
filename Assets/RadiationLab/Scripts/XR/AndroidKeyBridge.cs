using UnityEngine;

namespace RadiationLab
{
    /// <summary>
    /// Receives raw Android hardware key events from Plugins/Android/RadLabKeyBridge.java (which wraps the
    /// Unity window callback without replacing the activity). Used to identify the XREAL Beam Pro's physical
    /// buttons and to use them as a click. Keys reserved for the system or explicitly not wanted are ignored:
    /// Back, Home, Power, Volume, App switch, Menu.
    /// </summary>
    public class AndroidKeyBridge : MonoBehaviour
    {
        public const string ObjectName = "RadLab Android Key Bridge";

        /// <summary>Description of the last raw key event received (diagnostics).</summary>
        public static string LastKey { get; private set; } = "-";
        public static bool Installed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var go = new GameObject(ObjectName);
            DontDestroyOnLoad(go);
            go.AddComponent<AndroidKeyBridge>();
#endif
        }

        void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass("com.radlab.RadLabKeyBridge"))
                {
                    bridge.CallStatic("install", activity, gameObject.name);
                    Installed = true;
                    Debug.Log("[RadLab][Input] Android key bridge installed");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[RadLab][Input] Android key bridge not available: " + e.Message);
            }
#endif
        }

        // Called from Java: "keyCode,action,scanCode,repeatCount,KEYCODE_NAME"
        public void OnAndroidKey(string message)
        {
            var parts = message.Split(',');
            if (parts.Length < 5) return;
            int.TryParse(parts[0], out int keyCode);
            int.TryParse(parts[1], out int action);
            int.TryParse(parts[3], out int repeat);
            LastKey = $"{parts[4]} (code {keyCode}, scan {parts[2]}, {(action == 0 ? "DOWN" : "UP")})";
            Debug.Log("[RadLab][Input] Android key " + LastKey);
            if (action == 0 && repeat == 0 && !IsExcluded(keyCode))
                XrInput.NotifyPhysicalPress("Android " + parts[4]);
        }

        static bool IsExcluded(int keyCode)
        {
            switch (keyCode)
            {
                case 3:   // HOME
                case 4:   // BACK
                case 24:  // VOLUME_UP
                case 25:  // VOLUME_DOWN
                case 26:  // POWER
                case 82:  // MENU
                case 164: // VOLUME_MUTE
                case 187: // APP_SWITCH
                    return true;
                default:
                    return false;
            }
        }
    }
}
