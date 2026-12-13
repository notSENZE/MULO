using System;
using System.Collections.Generic;
using System.Linq;

// Small managed stand-ins for lifecycle tests; these do not emulate the Unity engine or Harmony.
namespace UnityEngine
{
    public class Component
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component => gameObject.GetComponentsInChildren<T>(includeInactive);
    }
    public class MonoBehaviour : Component { }
    public class Renderer : Component
    {
        public bool enabled = true;
        public bool forceRenderingOff;
    }
    public class GameObject
    {
        public string name;
        public List<GameObject> Children = new List<GameObject>();
        private readonly List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : Component => components.OfType<T>().FirstOrDefault();
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component =>
            components.OfType<T>().Concat(Children.SelectMany(x => x.GetComponentsInChildren<T>(includeInactive))).ToArray();
        public int GetInstanceID() => GetHashCode();
    }
}
namespace BepInEx
{
    public sealed class BepInPlugin : Attribute
    {
        public BepInPlugin(string guid, string name, string version) { }
    }
    public class BaseUnityPlugin : UnityEngine.MonoBehaviour
    {
        public ConfigFile Config = new ConfigFile();
        public TestLog Logger = new TestLog();
    }
    public sealed class ConfigFile
    {
        public Configuration.ConfigEntry<T> Bind<T>(string section, string key, T value, string description) => new Configuration.ConfigEntry<T> { Value = value };
    }
    public sealed class TestLog
    {
        public readonly List<string> Warnings = new List<string>();
        public void LogInfo(string message) { }
        public void LogWarning(string message) { Warnings.Add(message); }
    }
}
namespace BepInEx.Configuration { public class ConfigEntry<T> { public T Value; } }
namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string name, Type[] parameters) { }
    }
    public sealed class Harmony
    {
        public Harmony(string id) { }
        public void PatchAll(System.Reflection.Assembly assembly) { }
        public void UnpatchSelf() { }
    }
}
namespace Diz.Jobs { public delegate void YieldDelegate(); }
namespace EFT.CameraControl { public enum ECameraType { Default, Spectator } }
namespace EFT.InventoryLogic
{
    public class Item { public string TemplateId; }
    public class Weapon : Item { }
}
namespace EFT
{
    public interface IPlayer { }
    public class ObjectsFactory { public void CreateItemAsync() { } }
}
public class WeaponPrefab : UnityEngine.MonoBehaviour { public void ReturnToPool() { } }
