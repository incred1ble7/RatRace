using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using MouseGame.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MouseGame
{
    public enum SpatialCue : byte { Footstep, Jump, Landing, Dash, CatAttack, MouseHit, TrapPlace, TrapTrigger }

    // One instance per client. Scene transitions do not restart the menu track.
    public sealed class GameAudio : MonoBehaviour
    {
        public const string FoodPickup = "event:/food pickup";
        public const string FoodDeposit = "event:/food deposit";
        public const string Countdown = "event:/countdown tick";
        public const string CountdownGo = "event:/countdown go";
        public const string MatchEnd = "event:/match end";
        const float FadeSeconds = 0.6f;
        static GameAudio instance;
        readonly Dictionary<string, EventDescription> events = new Dictionary<string, EventDescription>();
        readonly HashSet<string> reported = new HashSet<string>();
        readonly Loop menu = new Loop("event:/menu music");
        readonly Loop game = new Loop("event:/ingame music");
        readonly Loop ambience = new Loop("event:/ambience");
        bool initializationFailed;
        bool matchEnded;
        StudioListener listener;
        Camera listenerCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
#if !UNITY_SERVER
            if (instance == null) new GameObject("RatRace Audio").AddComponent<GameAudio>();
#endif
        }

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        bool BanksReady()
        {
            if (initializationFailed) return false;
            try
            {
                // Initializing FMOD loads the banks configured in FMODStudioSettings.
                var studio = RuntimeManager.StudioSystem;
                return studio.isValid() && RuntimeManager.HaveAllBanksLoaded;
            }
            catch (System.Exception ex)
            {
                initializationFailed = true;
                Debug.LogWarning("[RatRace Audio] FMOD initialization failed: " + ex.Message);
                return false;
            }
        }

        bool TryEvent(string path, out EventDescription description)
        {
            description = default;
            if (!BanksReady() || reported.Contains(path)) return false;
            if (events.TryGetValue(path, out description) && description.isValid()) return true;
            var result = RuntimeManager.StudioSystem.getEvent(path, out description);
            if (result != FMOD.RESULT.OK || !description.isValid())
            {
                Report(path, result);
                return false;
            }
            events[path] = description;
            return true;
        }

        void Report(string path, FMOD.RESULT result)
        {
            if (reported.Add(path))
                Debug.LogWarning("[RatRace Audio] " + path + ": " + result);
        }

        public static void UiClick() => Play("event:/ui click");

        public static void Play(string path)
        {
            if (instance != null) instance.OneShot(path, Vector3.zero, false);
        }

        public static void PlaySpatial(SpatialCue cue, Vector3 position)
        {
            if (instance == null) return;
            string path;
            switch (cue)
            {
                case SpatialCue.Footstep: path = "event:/footsteps"; break;
                case SpatialCue.Jump: path = "event:/jump"; break;
                case SpatialCue.Landing: path = "event:/landing"; break;
                case SpatialCue.Dash: path = "event:/dash"; break;
                case SpatialCue.CatAttack: path = "event:/cat attack"; break;
                case SpatialCue.MouseHit: path = "event:/mouse hit"; break;
                case SpatialCue.TrapPlace: path = "event:/trap place"; break;
                case SpatialCue.TrapTrigger: path = "event:/trap trigger"; break;
                default: return;
            }
            instance.OneShot(path, position, true);
        }

        void OneShot(string path, Vector3 position, bool spatial)
        {
            if (!TryEvent(path, out var description)) return;
            if (spatial)
            {
                EnsureListener();
                if (listener == null) return;
                if (description.getMinMaxDistance(out _, out float maxDistance) == FMOD.RESULT.OK
                    && maxDistance > 0f && StudioListener.DistanceSquaredToNearestListener(position) > maxDistance * maxDistance)
                    return;
            }
            var result = description.createInstance(out var sound);
            if (result != FMOD.RESULT.OK || !sound.isValid()) { Report(path, result); return; }
            if (spatial) sound.set3DAttributes(RuntimeUtils.To3DAttributes(position));
            result = sound.start();
            if (result != FMOD.RESULT.OK) Report(path, result);
            sound.release();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (GameConfig.MapIndexOfScene(scene.name) < 0) return;
            matchEnded = false;
            game.Stop();
            ambience.Stop();
        }

        void Update()
        {
            if (!BanksReady()) return;
            EnsureListener();

            string scene = SceneManager.GetActiveScene().name;
            bool inMenu = scene == GameConfig.MenuScene || scene == GameConfig.LobbyScene;
            bool inGame = GameConfig.MapIndexOfScene(scene) >= 0;
            var match = MatchManager.Instance;
            if (inGame && match != null && match.IsSpawned && match.State.Value == MatchState.Ended)
                matchEnded = true;
            menu.Tick(this, inMenu);
            game.Tick(this, inGame && !matchEnded);
            ambience.Tick(this, inGame && !matchEnded);
        }

        void EnsureListener()
        {
            var camera = Camera.main;
            if (camera == null)
            {
                listener = null;
                listenerCamera = null;
                return;
            }
            if (listenerCamera != camera || listener == null)
            {
                listenerCamera = camera;
                listener = camera.GetComponent<StudioListener>();
                if (listener == null) listener = camera.gameObject.AddComponent<StudioListener>();
                if (!listener.enabled) listener.enabled = true;
            }
            // Camera orientation for stereo; local mouse position for attenuation.
            var mouse = NetMouse.Local;
            listener.AttenuationObject = mouse != null && mouse.IsSpawned ? mouse.gameObject : null;
        }

        void OnDestroy()
        {
            if (instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            menu.Stop();
            game.Stop();
            ambience.Stop();
            instance = null;
        }

        sealed class Loop
        {
            readonly string path;
            EventInstance sound;
            float gain;

            public Loop(string path) => this.path = path;

            public void Tick(GameAudio audio, bool wanted)
            {
                if (wanted && !sound.isValid())
                {
                    if (!audio.TryEvent(path, out var description)) return;
                    var result = description.createInstance(out sound);
                    if (result != FMOD.RESULT.OK || !sound.isValid()) { audio.Report(path, result); return; }
                    gain = 0f;
                    sound.setVolume(gain);
                    result = sound.start();
                    if (result != FMOD.RESULT.OK)
                    {
                        audio.Report(path, result);
                        Stop();
                        return;
                    }
                }
                if (!sound.isValid()) return;
                gain = Mathf.MoveTowards(gain, wanted ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
                sound.setVolume(gain);
                if (!wanted && gain <= 0f) Stop();
            }

            public void Stop()
            {
                if (sound.isValid())
                {
                    sound.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
                    sound.release();
                }
                sound.clearHandle();
                gain = 0f;
            }
        }
    }
}
