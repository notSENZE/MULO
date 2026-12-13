using System;
using System.Collections;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using Comfort.Common;
using EFT;
using EFT.Settings;
using EFT.UI;
using EFT.UI.Matchmaker;
using EFT.UI.Screens;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Senze.Mulo.Client
{
    internal sealed class MuloMenuPresentation
    {
        private static readonly AccessTools.FieldRef<GUISounds, AudioSource> NativeMusic =
            AccessTools.FieldRefAccess<GUISounds, AudioSource>("audioSource_3");
        internal static MuloMenuPresentation Instance { get; private set; }
        private readonly Plugin _host;
        private readonly ManualLogSource _log;
        private readonly ConfigEntry<bool> _backgroundEnabled;
        private readonly ConfigEntry<bool> _animationEnabled;
        private readonly ConfigEntry<bool> _musicEnabled;
        private readonly ConfigEntry<int> _musicVolume;
        private MenuScreen _menu;
        private RawImage _image;
        private MuloMenuWeather _weather;
        private Texture2D _texture;
        private AudioClip _clip;
        private AudioSource _source;
        private GameObject _audioObject;
        private bool _musicRequested;
        private bool _audioReset;
        private readonly string _musicPath;
        private readonly string _defaultMarker;
        private bool _defaultAttempted;
        private AudioSource _mutedNativeSource;
        private bool _previousMute;
        private bool _mainEnvironment = true;
        private UnityWebRequest _request;
        private Coroutine _loadingMusic;

        public MuloMenuPresentation(Plugin host, ConfigFile config, ManualLogSource log, string directory)
        {
            _defaultMarker = Path.Combine(directory, "menu", "default-background.applied");
            _musicPath = Path.Combine(directory, "menu", "Mulo_Dikhel.mp3");
            _host = host;
            _log = log;
            _backgroundEnabled = config.Bind("Main menu", "Background enabled",
                ReadLegacy(config, "Hintergrundbild aktiv", true),
                "Show the Mulo background when selected in Tarkov's Main menu background list.");
            _animationEnabled = config.Bind("Main menu", "Background animation enabled", true,
                "Show falling rain and drifting fog over the Mulo background.");
            _musicEnabled = config.Bind("Main menu", "Music enabled",
                ReadLegacy(config, "Musik aktiv", true),
                "Play Mulo's menu music independently of Tarkov's music setting. Overall volume remains effective.");
            _musicVolume = config.Bind("Main menu", "Music volume (%)",
                ReadLegacy(config, "Musiklautstärke (%)", 3),
                new ConfigDescription("Mulo menu music volume.", new AcceptableValueRange<int>(0, 100)));
            config.Save();
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            Instance = this;
            LoadImage(Path.Combine(directory, "menu", "Mulo_1440.png"));
            _loadingMusic = host.StartCoroutine(LoadMusic(_musicPath));
        }

        internal void ConfigureDefault()
        {
            if (_defaultAttempted || File.Exists(_defaultMarker)) return;
            _defaultAttempted = true;
            var game = Singleton<SettingsManager>.Instance.Game;
            game.Settings.EnvironmentUiType.Value = (EEnvironmentUIType)MuloIdentity.MenuEnvironmentType;
            _host.StartCoroutine(SaveDefault(game.Save()));
        }

        private IEnumerator SaveDefault(System.Threading.Tasks.Task save)
        {
            while (!save.IsCompleted) yield return null;
            if (save.IsFaulted || save.IsCanceled)
            {
                _log.LogWarning("Mulo default background could not be saved: " + save.Exception?.GetBaseException().Message);
                yield break;
            }
            try { File.WriteAllText(_defaultMarker, "MuloEnvironmentUiType"); }
            catch (IOException exception) { _log.LogWarning("Mulo default marker could not be saved: " + exception.Message); }
            Plugin.LogEncounter("Mulo main menu background selected and saved as the initial default.");
        }

        private void OnAudioConfigurationChanged(bool deviceChanged) { _audioReset = true; }

        private static T ReadLegacy<T>(ConfigFile config, string key, T defaultValue)
        {
            var entry = config.Bind("Hauptmenü", key, defaultValue);
            var value = entry.Value;
            config.Remove(entry.Definition);
            return value;
        }

        private void LoadImage(string path)
        {
            if (!File.Exists(path))
            {
                _log.LogWarning("Mulo menu image missing: " + path);
                return;
            }
            byte[] bytes;
            try { bytes = File.ReadAllBytes(path); }
            catch (IOException exception)
            {
                _log.LogWarning("Mulo menu image could not be read: " + exception.Message);
                return;
            }
            _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(_texture, bytes, true))
            {
                UnityEngine.Object.Destroy(_texture);
                _texture = null;
                _log.LogWarning("Mulo menu image could not be decoded.");
                return;
            }
            Plugin.LogEncounter("Mulo menu image loaded: " + _texture.width + "x" + _texture.height + ".");
        }

        private IEnumerator LoadMusic(string path)
        {
            if (!File.Exists(path))
            {
                _log.LogWarning("Mulo menu music missing: " + path);
                yield break;
            }
            _request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG);
            yield return _request.SendWebRequest();
            if (_request.result != UnityWebRequest.Result.Success)
                _log.LogWarning("Mulo menu music could not be loaded: " + _request.error);
            else
            {
                _clip = DownloadHandlerAudioClip.GetContent(_request);
                if (_clip != null)
                {
                    _clip.name = "Mulo_Dikhel";
                    Plugin.LogEncounter("Mulo menu music loaded.");
                }
            }
            _request.Dispose();
            _request = null;
            _loadingMusic = null;
        }

        internal void Bind(MenuScreen menu)
        {
            _mainEnvironment = true;
            if (_menu == menu) return;
            if (_image != null) UnityEngine.Object.Destroy(_image.gameObject);
            _image = null;
            _weather = null;
            _menu = menu;
        }

        internal void SetMainEnvironment(bool value) { _mainEnvironment = value; }

        public void Update()
        {
            if (_audioReset)
            {
                _audioReset = false;
                if (_source != null) _source.Stop();
                _musicRequested = false;
                if (_loadingMusic != null) _host.StopCoroutine(_loadingMusic);
                if (_request != null) { _request.Abort(); _request.Dispose(); _request = null; }
                if (_source != null) _source.clip = null;
                if (_clip != null) UnityEngine.Object.Destroy(_clip);
                _clip = null;
                Plugin.LogEncounter("Mulo menu audio configuration changed; reloading runtime music clip.");
                _loadingMusic = _host.StartCoroutine(LoadMusic(_musicPath));
            }
            var inRaid = Singleton<AbstractGame>.Instantiated && Singleton<AbstractGame>.Instance.InRaid;
            var screenType = EftScreenManager.Instance.CurrentBaseScreenController?.ScreenType;
            var weaponPreview = screenType == EEftScreenType.WeaponModding || screenType == EEftScreenType.EditBuild;
            var active = _menu != null && _menu.gameObject.activeInHierarchy && _mainEnvironment && !inRaid;
            var imageVisible = !inRaid && !weaponPreview && _backgroundEnabled.Value && _texture != null && MuloMenuEnvironment.Selected
                && MonoBehaviourSingleton<EnvironmentUI>.Instance.IsActive;
            if (imageVisible && _image == null && _menu != null)
            {
                var background = new GameObject("Mulo main menu background", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                var rect = (RectTransform)background.transform;
                var canvas = _menu.GetComponentInParent<Canvas>().rootCanvas;
                rect.SetParent(canvas.transform, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                _image = background.GetComponent<RawImage>();
                _image.raycastTarget = false;
                _image.texture = _texture;
                var weather = new GameObject("Mulo menu weather", typeof(RectTransform), typeof(MuloMenuWeather));
                var weatherRect = (RectTransform)weather.transform;
                weatherRect.SetParent(rect, false);
                weatherRect.anchorMin = Vector2.zero;
                weatherRect.anchorMax = Vector2.one;
                weatherRect.offsetMin = Vector2.zero;
                weatherRect.offsetMax = Vector2.zero;
                _weather = weather.GetComponent<MuloMenuWeather>();
                _weather.Initialize();
            }
            if (_image != null)
            {
                _image.gameObject.SetActive(imageVisible);
                if (_weather != null) _weather.gameObject.SetActive(_animationEnabled.Value);
                if (imageVisible)
                {
                    var size = _image.rectTransform.rect.size;
                    MuloMenuRules.VisibleArea((float)_texture.width / _texture.height,
                        size.y > 0f ? size.x / size.y : (float)Screen.width / Screen.height, out var width, out var height);
                    _image.uvRect = new Rect((1f - width) * 0.5f, (1f - height) * 0.5f, width, height);
                }
            }
            var musicActive = active && _musicEnabled.Value && _clip != null && Singleton<SettingsManager>.Instantiated;
            if (!musicActive)
            {
                if (_source != null && _musicRequested) _source.Stop();
                _musicRequested = false;
                RestoreNativeMusic();
                return;
            }
            var native = Singleton<GUISounds>.Instantiated ? NativeMusic(Singleton<GUISounds>.Instance) : null;
            if (_source == null)
            {
                _audioObject = new GameObject("Mulo menu music");
                UnityEngine.Object.DontDestroyOnLoad(_audioObject);
                _source = _audioObject.AddComponent<AudioSource>();
                _source.enabled = true;
                _source.mute = false;
                _source.playOnAwake = false;
                _source.loop = true;
                _source.spatialBlend = 0f;
                _source.ignoreListenerVolume = false;
                _source.outputAudioMixerGroup = null;
                _source.clip = _clip;
            }
            if (_source.clip != _clip) _source.clip = _clip;
            var settings = Singleton<SettingsManager>.Instance.Sound.Settings;
            var master = settings.OverallVolume.Value;
            _source.volume = MuloMenuRules.MusicGain(_musicVolume.Value, master, settings.GetRealSoundValue(master));
            if (_mutedNativeSource != native)
            {
                RestoreNativeMusic();
                _mutedNativeSource = native;
                if (native != null)
                {
                    _previousMute = native.mute;
                    native.mute = true;
                }
            }
            if (MuloMenuRules.ShouldStartMusic(active, AudioListener.pause, _musicRequested))
            {
                _musicRequested = true;
                _source.Play();
            }
        }

        private void RestoreNativeMusic()
        {
            if (_mutedNativeSource != null) _mutedNativeSource.mute = _previousMute;
            _mutedNativeSource = null;
        }

        public void Dispose()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
            RestoreNativeMusic();
            if (_loadingMusic != null) _host.StopCoroutine(_loadingMusic);
            if (_request != null) { _request.Abort(); _request.Dispose(); _request = null; }
            if (_source != null) _source.Stop();
            if (_audioObject != null) UnityEngine.Object.Destroy(_audioObject);
            if (_image != null) UnityEngine.Object.Destroy(_image.gameObject);
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
            if (_clip != null) UnityEngine.Object.Destroy(_clip);
            Instance = null;
        }
    }

    [HarmonyPatch(typeof(MenuScreen), nameof(MenuScreen.Show), new[] { typeof(Profile), typeof(MatchmakerPlayersController), typeof(ESessionMode) })]
    internal static class MuloMenuShownPatch
    {
        private static void Postfix(MenuScreen __instance)
        {
            MuloMenuPresentation.Instance?.Bind(__instance);
            if (__instance._alphaWarningGameObject != null) __instance._alphaWarningGameObject.SetActive(false);
        }
    }

    [HarmonyPatch(typeof(MenuScreen), nameof(MenuScreen.ChangeToReconnectionAvailable))]
    internal static class MuloMenuBetaBannerPatch
    {
        private static void Postfix(MenuScreen __instance)
        {
            if (__instance._alphaWarningGameObject != null) __instance._alphaWarningGameObject.SetActive(false);
        }
    }

    [HarmonyPatch(typeof(EnvironmentUI), nameof(EnvironmentUI.SetAsMain))]
    internal static class MuloMenuEnvironmentPatch
    {
        private static void Postfix(bool isMain) { MuloMenuPresentation.Instance?.SetMainEnvironment(isMain); }
    }
}
