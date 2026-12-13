using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using EFT.CameraControl;
using EFT.InventoryLogic;
using KolodkaRemover;
using UnityEngine;

internal static class Program
{
    private static int assertions;

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new Exception(message);
    }

    private static object Invoke(Type type, string method, object instance, params object[] args) =>
        type.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Invoke(instance, args);

    private static Task<GameObject> Complete(Item item, Task<GameObject> task)
    {
        object[] args = { item, ECameraType.Default, true, task };
        Invoke(typeof(CreateWeaponModelPatch), "Postfix", null, args);
        return (Task<GameObject>)args[3];
    }

    private static Renderer AddRenderer(GameObject model, string name, bool enabled = true, bool forceOff = false)
    {
        var child = new GameObject(name);
        model.Children.Add(child);
        var renderer = child.AddComponent<Renderer>();
        renderer.enabled = enabled;
        renderer.forceRenderingOff = forceOff;
        return renderer;
    }

    private static async Task Main()
    {
        var plugin = new Plugin();
        Invoke(typeof(Plugin), "Awake", plugin);
        var clone = new Weapon { TemplateId = Plugin.WeaponTemplateId };
        var original = new Weapon { TemplateId = "original-ak74m" };
        var model = new GameObject("Weapon_root");
        var prefab = model.AddComponent<WeaponPrefab>();
        var first = AddRenderer(model, "ak74m_kolodka_LOD0");
        var second = AddRenderer(model, "weapon_izhmash_ak74m_kolodka_LOD0", false, true);
        var unrelated = AddRenderer(model, "ak74m_kolodka_LOD0_extra");

        await Complete(original, Task.FromResult(model));
        Check(first.enabled && !first.forceRenderingOff, "Original weapon changed.");
        Check(model.GetComponent<KolodkaVisibility>() == null, "Original received a component.");

        Task<GameObject> synchronous = Complete(clone, Task.FromResult(model));
        Check(synchronous.IsCompletedSuccessfully, "Synchronous creation now yields.");
        Check(ReferenceEquals(await synchronous, model), "Returned a different model.");
        Check(!first.enabled && first.forceRenderingOff, "First name not hidden.");
        Check(!second.enabled && second.forceRenderingOff, "Second name not hidden.");
        Check(unrelated.enabled && !unrelated.forceRenderingOff, "Unrelated renderer changed.");

        plugin.Apply(clone, model, ECameraType.Default, true);
        first.enabled = true;
        Check(first.forceRenderingOff, "Native enabled override can reveal Kolodka.");
        Invoke(typeof(ReturnWeaponModelPatch), "Prefix", null, prefab);
        Check(first.enabled && !first.forceRenderingOff, "Pool return failed to restore initial true/false.");
        Check(!second.enabled && second.forceRenderingOff, "Pool return failed to preserve initial false/true.");
        Invoke(typeof(ReturnWeaponModelPatch), "Prefix", null, prefab);
        Check(first.enabled && !first.forceRenderingOff, "Duplicate return changed state.");

        for (int i = 0; i < 100; i++)
        {
            await Complete(clone, Task.FromResult(model));
            Invoke(typeof(ReturnWeaponModelPatch), "Prefix", null, prefab);
            await Complete(original, Task.FromResult(model));
            Check(first.enabled && !first.forceRenderingOff, "Clone/original pool reuse leaked state.");
        }
        await Complete(clone, Task.FromResult(model));
        await Complete(original, Task.FromResult(model));
        Check(first.enabled && !first.forceRenderingOff, "Defensive reassignment failed.");

        var pending = new TaskCompletionSource<GameObject>();
        Task<GameObject> wrapped = Complete(clone, pending.Task);
        Check(!wrapped.IsCompleted && first.enabled, "Modified model before async completion.");
        pending.SetResult(model);
        Check(ReferenceEquals(await wrapped, model) && !first.enabled, "Async completion did not apply.");
        Invoke(typeof(ReturnWeaponModelPatch), "Prefix", null, prefab);
        Check(await Complete(clone, Task.FromResult<GameObject>(null)) == null, "Null creation result changed.");

        var failure = new InvalidOperationException("creation failed");
        try { await Complete(clone, Task.FromException<GameObject>(failure)); throw new Exception("Failure swallowed."); }
        catch (InvalidOperationException e) { Check(ReferenceEquals(e, failure), "Creation error replaced."); }
        Task<GameObject> canceled = Complete(clone, Task.FromCanceled<GameObject>(new CancellationToken(true)));
        try { await canceled; throw new Exception("Cancellation swallowed."); }
        catch (OperationCanceledException) { Check(canceled.IsCanceled, "Canceled task lost its status."); }
        var ordinaryTask = Task.FromResult(model);
        Check(ReferenceEquals(Complete(new Item(), ordinaryTask), ordinaryTask), "Non-weapon task wrapped.");

        var missing = new GameObject("Missing");
        await Complete(clone, Task.FromResult(missing));
        Check(plugin.Logger.Warnings.Count == 1, "Missing renderer not reported.");
        await Complete(clone, Task.FromResult(model));
        Invoke(typeof(Plugin), "OnDestroy", plugin);
        Check(first.enabled && !first.forceRenderingOff && Plugin.Instance == null, "Plugin unload did not restore.");
        Console.WriteLine($"PASS: {assertions} assertions on production source. Unity/BepInEx/Harmony are managed test doubles; in-game validation remains required.");
    }
}
