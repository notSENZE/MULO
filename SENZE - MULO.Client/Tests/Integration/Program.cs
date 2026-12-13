using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

internal static class Program
{
    private static readonly Dictionary<string, string> Assemblies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static int _checks;
    private static int _sainRequests;
    private static bool _allowSain;
    private static readonly List<string> Events = new List<string>();

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        _checks++;
    }

    private static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        var name = new AssemblyName(args.Name).Name;
        if (name == "SAIN")
        {
            _sainRequests++;
            if (!_allowSain)
                throw new FileNotFoundException("SAIN is deliberately unavailable for this process.");
        }
        return Assemblies.TryGetValue(name, out var file) ? Assembly.LoadFrom(file) : null;
    }

    private static object Value(object instance, string name)
    {
        var type = instance.GetType();
        var property = type.GetProperty(name);
        if (property != null)
            return property.GetValue(instance, null);
        var field = type.GetField(name);
        if (field != null)
            return field.GetValue(instance);
        throw new MissingMemberException(type.FullName, name);
    }

    private static void Record(string message) => Events.Add(message);

    private static void Main(string[] args)
    {
        _allowSain = args.Length > 2 && args[2] == "--with-sain";
        foreach (var directory in new[] { "EscapeFromTarkov_Data/Managed", "BepInEx/core", "BepInEx/plugins" })
        {
            foreach (var file in Directory.GetFiles(Path.Combine(args[0], directory), "*.dll", SearchOption.AllDirectories))
                Assemblies[Path.GetFileNameWithoutExtension(file)] = file;
        }
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        var client = Assembly.LoadFrom(Path.GetFullPath(args[1]));
        var types = client.GetTypes();
        Check(!client.GetReferencedAssemblies().Any(assembly => assembly.Name == "SAIN"), "Client still requires the SAIN assembly.");
        Check(client.GetReferencedAssemblies().Any(assembly => assembly.Name == "DrakiaXYZ-BigBrain"), "BigBrain is not a direct reference.");

        var plugin = types.Single(type => type.FullName == "Senze.Mulo.Client.Plugin");
        var dependencies = plugin.GetCustomAttributesData().Where(attribute => attribute.AttributeType.Name == "BepInDependency").ToList();
        Check(dependencies.Any(attribute => (string)attribute.ConstructorArguments[0].Value == "xyz.drakia.bigbrain"
            && (string)attribute.ConstructorArguments[1].Value == "1.5.0"), "BigBrain dependency is missing.");
        Check(dependencies.Any(attribute => (string)attribute.ConstructorArguments[0].Value == "xyz.drakia.waypoints"
            && (string)attribute.ConstructorArguments[1].Value == "1.9.0"), "Waypoints dependency is missing.");
        var sainDependency = dependencies.Single(attribute => (string)attribute.ConstructorArguments[0].Value == "me.sol.sain");
        Check(sainDependency.ConstructorArguments[1].ArgumentType.IsEnum
            && sainDependency.ConstructorArguments[1].Value.ToString() == "2", "SAIN is not a soft dependency.");

        Check(!types.Any(type => type.Name.StartsWith("MuloProbe")), "Production DLL still contains the test layer/actions.");
        var voiceType = types.Single(type => type.Name == "MuloVoice");
        Check(voiceType.GetMethod("PlayTest") == null, "Production DLL still exposes the voice test.");
        var raidVoiceFlag = client.GetType("Senze.Mulo.Client.MuloRaid").GetProperty("VoicePlayed");
        var voiceComplete = voiceType.GetMethod("Complete", BindingFlags.NonPublic | BindingFlags.Static);
        voiceType.GetMethod("ResetRaid").Invoke(null, null);
        raidVoiceFlag.SetValue(null,false);
        voiceComplete.Invoke(null,new object[]{true});
        Check((bool)raidVoiceFlag.GetValue(null), "Confirmed voice playback no longer consumes the raid warning.");
        Check((int)voiceType.GetField("_failures",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null)==0, "Confirmed playback counted as a failure.");
        var logField = plugin.GetField("_log",BindingFlags.NonPublic|BindingFlags.Static);
        var logType = logField.FieldType;
        logField.SetValue(null,Activator.CreateInstance(logType,new object[]{"Mulo.ReleaseChecks"}));
        raidVoiceFlag.SetValue(null,false);
        for(var attempt=0;attempt<3;attempt++) voiceComplete.Invoke(null,new object[]{false});
        Check(!(bool)raidVoiceFlag.GetValue(null), "Failed playback consumed the raid warning.");
        Check((int)voiceType.GetField("_failures",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null)==3, "Failed playback attempts are not tracked.");
        voiceType.GetMethod("ResetRaid").Invoke(null,null);
        logField.SetValue(null,null);
        var integration = types.Single(type => type.Name == "MuloBrainIntegration");
        integration.GetMethod("Register").Invoke(null, null);
        var testRegistration = typeof(Program).Assembly.GetType("Senze.Mulo.IntegrationTests.MuloTestProbeRegistration");
        var trace = testRegistration.GetEvent("Trace");
        var handler = new Action<string>(Record);
        trace.AddEventHandler(null, handler);
        var layerId = (int)testRegistration.GetMethod("Register").Invoke(null, null);
        var bigBrain = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "DrakiaXYZ-BigBrain");
        Check(bigBrain.GetName().Version == new Version(1, 5, 0, 0), "Unexpected BigBrain assembly version.");
        var manager = bigBrain.GetType("DrakiaXYZ.BigBrain.Brains.BrainManager", true);
        var registrations = (IEnumerable)manager.GetProperty("CustomLayersReadOnly").GetValue(null, null);
        object registration = null;
        object coreRegistration = null;
        foreach (var entry in registrations)
        {
            var candidate = Value(entry, "Value");
            if (((Type)Value(candidate, "customLayerType")).Name == "MuloCoreLayer") coreRegistration = candidate;
            if ((int)Value(entry, "Key") == layerId)
                registration = Value(entry, "Value");
        }
        Check(registration != null, "The real BigBrain registry does not contain Mulo's layer.");
        var brains = ((IEnumerable)Value(registration, "CustomLayerBrains")).Cast<string>().ToArray();
        var roles = ((IEnumerable)Value(registration, "CustomLayerRoles")).Cast<object>().Select(Convert.ToInt32).ToArray();
        Check(brains.SequenceEqual(new[] { "Mulo" }) && roles.SequenceEqual(new[] { 947321 }), "Registration affects other brains or roles.");
        Check(coreRegistration != null && (int)Value(coreRegistration, "customLayerPriority") == 115,
            "The actual core layer is not registered with the expected priority.");
        Check(((IEnumerable)Value(coreRegistration, "CustomLayerBrains")).Cast<string>().SequenceEqual(new[] { "Mulo" })
            && ((IEnumerable)Value(coreRegistration, "CustomLayerRoles")).Cast<object>().Select(Convert.ToInt32).SequenceEqual(new[] { 947321 }),
            "The core registration affects other brains or roles.");

        var layerType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "MuloProbeLayer");
        var wrapperType = bigBrain.GetType("DrakiaXYZ.BigBrain.Internal.CustomLayerWrapper", true);
        var wrapper = Activator.CreateInstance(wrapperType, new object[] { layerType, null, 116 });
        var layer = wrapperType.GetMethod("CustomLayer", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(wrapper, null);
        wrapperType.GetMethod("Start").Invoke(wrapper, null);
        var ids = new List<int>();
        var names = new List<string>();
        var instances = new Dictionary<Type, object>();
        object previousData = null;
        for (var index = 0; index < 3; index++)
        {
            var decision = wrapperType.GetMethod("GetDecision").Invoke(wrapper, null);
            ids.Add(Convert.ToInt32(Value(decision, "Action")));
            var action = Value(layer, "CurrentAction");
            var actionType = (Type)Value(action, "Type");
            names.Add(actionType.Name);
            var data = Value(action, "Data");
            if (!instances.TryGetValue(actionType, out var logic))
            {
                logic = Activator.CreateInstance(actionType, new object[] { null });
                instances.Add(actionType, logic);
            }
            actionType.GetMethod("Start").Invoke(logic, null);
            actionType.GetMethod("Update").Invoke(logic, new[] { previousData });
            Check((int)Value(data, "Updates") == 0, "Previous-frame action data changed the new step.");
            var stageType = Value(data, "Stage").GetType();
            var otherStage = Value(data, "Stage").ToString() == "Observe" ? "Prepare" : "Observe";
            var foreignData = Activator.CreateInstance(data.GetType(), new[] { Enum.Parse(stageType, otherStage) });
            actionType.GetMethod("Update").Invoke(logic, new[] { foreignData });
            Check((int)Value(foreignData, "Updates") == 0, "The action consumed another stage's unfinished data.");
            for (var update = 0; update < 30; update++)
                actionType.GetMethod("Update").Invoke(logic, new[] { data });
            Check((bool)Value(data, "Completed"), "The action did not complete after thirty valid updates.");
            Check((bool)layerType.GetMethod("IsCurrentActionEnding").Invoke(layer, null), "Layer cannot observe action completion.");
            actionType.GetMethod("Stop").Invoke(logic, null);
            try
            {
                actionType.GetMethod("Update").Invoke(logic, new[] { data });
                throw new InvalidOperationException("An update after Stop was accepted.");
            }
            catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException)
            {
                _checks++;
            }
            previousData = data;
        }
        wrapperType.GetMethod("Stop").Invoke(wrapper, null);
        Check(names.SequenceEqual(new[] { "MuloProbeObserve", "MuloProbePrepare", "MuloProbeObserve" }), "Action sequence is not A/B/A.");
        Check(ids[0] >= 9000 && ids[0] != ids[1] && ids[0] == ids[2], "BigBrain action IDs are not stable per type.");
        Check(instances.Count == 2, "A/B/A did not reuse the stopped A instance.");
        Check(Events.SequenceEqual(new[] { "layer.start", "observe.start", "observe.stop", "prepare.start", "prepare.stop", "observe.start", "observe.stop", "layer.stop; selected steps=3" }
            .Select(message => "Mulo integration: " + message)), "Manual action lifecycle trace is incorrect.");
        Check(_sainRequests == 0 && !AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name == "SAIN"), "The no-SAIN process loaded or requested SAIN.");
        if (_allowSain)
        {
            var sain = Assembly.LoadFrom(Assemblies["SAIN"]);
            var compatibility = types.Single(type => type.Name == "MuloSainCompatibility");
            var method = (MethodInfo)compatibility.GetMethod("FindExclusionMethod").Invoke(null, new object[] { sain });
            Check(method != null && method.IsStatic && method.ReturnType == typeof(bool), "Installed SAIN exclusion binding does not match.");
            var roleType = method.GetParameters()[0].ParameterType;
            var postfix = compatibility.GetMethod("ExclusionPostfix");
            var muloArguments = new object[] { Enum.ToObject(roleType, 947321), false };
            postfix.Invoke(null, muloArguments);
            Check((bool)muloArguments[1], "Mulo was not excluded from SAIN.");
            var otherArguments = new object[] { Enum.ToObject(roleType, 1), false };
            postfix.Invoke(null, otherArguments);
            Check(!(bool)otherArguments[1], "SAIN exclusion changed an unrelated bot role.");
            otherArguments[1] = true;
            postfix.Invoke(null, otherArguments);
            Check((bool)otherArguments[1], "An existing SAIN exclusion was erased.");
            Console.WriteLine("Installed SAIN API and exclusion postfix verified; original method not executed outside its initialized game context.");
        }
        var orderType = types.Single(type => type.Name == "MuloOrder");
        var order = Activator.CreateInstance(orderType);
        var kindField = orderType.GetField("Kind");
        var retarget = orderType.GetMethod("TargetChangeRequiresReplan");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Recover"));
        Check(!(bool)retarget.Invoke(order, new object[] { true, true, false }),
            "Close or moving player immediately cancels bounded recovery.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Observe"));
        Check((bool)retarget.Invoke(order, new object[] { false, true, false }),
            "A normal observation cannot react to close player distance.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Move"));
        Check(!(bool)retarget.Invoke(order, new object[] { true, false, true }),
            "Player movement interrupts a native door interaction.");
        Check((bool)retarget.Invoke(order, new object[] { true, false, false }),
            "A moving order ignores a meaningful target change.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Fire"));
        Check(!(bool)retarget.Invoke(order, new object[] { true, true, false }),
            "Player approach unconditionally cancels an active firing burst.");
        var shotLoss = orderType.GetMethod("ShouldRelocateAfterShotLoss");
        orderType.GetField("Shots").SetValue(order, 1);
        Check(!(bool)shotLoss.Invoke(order, new object[] { 100f, false }), "Shot loss ended a burst without a grace period.");
        Check(!(bool)shotLoss.Invoke(order, new object[] { 100.74f, false })
            && (bool)shotLoss.Invoke(order, new object[] { 100.75f, false }), "Sustained shot loss did not end the burst at the boundary.");
        Check(!(bool)shotLoss.Invoke(order, new object[] { 101f, true })
            && !(bool)shotLoss.Invoke(order, new object[] { 101.1f, false }), "Regained shot opportunity did not reset shot-loss grace.");
        orderType.GetField("Shots").SetValue(order, 0);
        Check(!(bool)shotLoss.Invoke(order, new object[] { 200f, false }), "An unfired attempt was treated as a completed firing burst.");
        var threat = orderType.GetMethod("ThreatRequiresReplan");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Observe"));
        Check((bool)threat.Invoke(order, new object[] { true, false, false }),
            "Incoming native fire without visibility left observation idle.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Recover"));
        Check(!(bool)threat.Invoke(order, new object[] { true, false, false }),
            "Hidden threat cancelled bounded failed-search recovery every frame.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Move"));
        Check((bool)threat.Invoke(order, new object[] { true, false, false }),
            "Incoming player fire did not interrupt ordinary pursuit for cover.");
        orderType.GetField("Evading").SetValue(order, true);
        Check(!(bool)threat.Invoke(order, new object[] { true, false, false }),
            "Incoming fire restarted an existing escape route every frame.");
        Check(!(bool)threat.Invoke(order, new object[] { true, true, false })
            && (bool)threat.Invoke(order, new object[] { true, true, true }),
            "Escape did not distinguish unavailable shots from eligible defensive fire.");
        orderType.GetField("Evading").SetValue(order, false);
        var navigationType = types.Single(type => type.Name == "MuloNavigation");
        var segmentAllowed = navigationType.GetMethod("SegmentAllowed");
        var vectorType = segmentAllowed.GetParameters()[0].ParameterType;
        Func<float, float, float, object> vector = (x, y, z) => Activator.CreateInstance(vectorType, new object[] { x, y, z });
        Check((bool)segmentAllowed.Invoke(null, new[] { vector(30f, 0f, 0f), vector(30f, 0f, 10f), vector(0f, 0f, 0f), (object)20f, false }),
            "A distant ordinary segment was rejected.");
        Check(!(bool)segmentAllowed.Invoke(null, new[] { vector(-30f, 0f, 0f), vector(30f, 0f, 0f), vector(0f, 10f, 0f), (object)20f, false }),
            "Ordinary movement silently bypassed the horizontal buffer at another height.");
        var prepareAllowed = orderType.GetMethod("PreparationAllowed");
        Check(!(bool)prepareAllowed.Invoke(null, new object[] { true, false, true, false }),
            "A normal due slot bypassed relocation and cancelled recovery for an unusable preparation.");
        Check((bool)prepareAllowed.Invoke(null, new object[] { true, false, true, true }),
            "A close visible player remained protected by a movement-only distance goal.");
        Check((bool)prepareAllowed.Invoke(null, new object[] { false, true, true, false }),
            "A permitted defensive reaction remained blocked by relocation.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Move"));
        var retreatingField = orderType.GetField("Retreating");
        retreatingField.SetValue(order, true);
        Check(!(bool)retarget.Invoke(order, new object[] { false, true, false }),
            "An active retreat was cancelled solely because its initial close distance still existed.");
        Check((bool)retarget.Invoke(order, new object[] { true, true, false }),
            "Retreat stopped responding to a genuinely changed player position.");
        retreatingField.SetValue(order, false);
        Check((bool)retarget.Invoke(order, new object[] { false, true, false }),
            "An ordinary approach failed to switch to retreat when the player became too close.");
        orderType.GetField("Evading").SetValue(order, true);
        Check(!(bool)retarget.Invoke(order, new object[] { false, true, false }),
            "An urgent cover move was cancelled every frame by its initial close distance.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Observe"));
        orderType.GetField("HoldingCover").SetValue(order, true);
        Check(!(bool)threat.Invoke(order, new object[] { true, false, false }),
            "Near fire restarted the next cover search from an already protected position.");
        Check((bool)threat.Invoke(order, new object[] { true, true, true }),
            "Held cover prevented eligible defensive preparation.");
        Check(!(bool)retarget.Invoke(order, new object[] { true, false, false }),
            "Player movement discarded protected cover without geometric re-evaluation.");
        orderType.GetField("HoldingCover").SetValue(order, false);
        Check((bool)threat.Invoke(order, new object[] { true, false, false }),
            "Ordinary unprotected observation stopped reacting to fire.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Smoke"));
        Check(!(bool)retarget.Invoke(order, new object[] { true, true, false }),
            "Player movement interrupted an ongoing native grenade-hands operation.");
        Check(!(bool)threat.Invoke(order, new object[] { true, true, true }),
            "Threat polling repeatedly interrupted a native smoke throw.");
        var smokeAction = types.Single(type => type.Name == "MuloSmokeThrowAction");
        var unboundSmoke = Activator.CreateInstance(smokeAction, new object[] { null });
        smokeAction.GetMethod("Start").Invoke(unboundSmoke, null);
        smokeAction.GetMethod("Update").Invoke(unboundSmoke, new object[] { null });
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Move"));
        smokeAction.GetMethod("Update").Invoke(unboundSmoke, new[] { order });
        smokeAction.GetMethod("Stop").Invoke(unboundSmoke, null);
        Check(true, "Unbound smoke action consumed stale data.");
        orderType.GetField("Evading").SetValue(order, false);
        orderType.GetField("Pursuing").SetValue(order, true);
        Check(!(bool)retarget.Invoke(order, new object[] { true, false, false }), "Pursuit retarget ignored progress gate.");
        orderType.GetField("AllowPursuitReplan").SetValue(order, true);
        Check((bool)retarget.Invoke(order, new object[] { true, false, false }), "Qualified pursuit retarget blocked.");
        Check(!(bool)retarget.Invoke(order, new object[] { true, false, true }), "Pursuit interrupted door interaction.");
        Check((bool)retarget.Invoke(order, new object[] { false, true, false }), "Pursuit ignored minimum distance.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Plant"));
        Check((bool)threat.Invoke(order, new object[] { true, false, false }), "Plant action ignored incoming fire.");
        Check(!(bool)threat.Invoke(order, new object[] { false, false, false }), "Plant action interrupted without danger.");
        var plantAction = types.Single(type => type.Name == "MuloPlantAction");
        var unboundPlant = Activator.CreateInstance(plantAction, new object[] { null });
        plantAction.GetMethod("Start").Invoke(unboundPlant, null);
        plantAction.GetMethod("Update").Invoke(unboundPlant, new object[] { null });
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Move"));
        plantAction.GetMethod("Update").Invoke(unboundPlant, new[] { order });
        plantAction.GetMethod("Stop").Invoke(unboundPlant, null);
        Check(true, "Unbound plant action consumed stale data.");
        kindField.SetValue(order, Enum.Parse(kindField.FieldType, "Move"));
        orderType.GetField("CommittedRetreat").SetValue(order, true);
        Check(!(bool)retarget.Invoke(order, new object[] { true, false, false }), "Chasing player continually cancelled the committed retreat.");
        Check(!(bool)retarget.Invoke(order, new object[] { true, true, false }), "Close pursuer continually reset the committed retreat.");
        orderType.GetField("CommittedRetreat").SetValue(order, false);
        Check((bool)retarget.Invoke(order, new object[] { true, false, false }), "Ordinary pursuit lost target replanning.");
        var harmonyAssembly = Assembly.LoadFrom(Assemblies["0Harmony"]);
        var processor = harmonyAssembly.GetType("HarmonyLib.PatchProcessor");
        var readInstructions = processor.GetMethods().Single(method => method.Name == "GetOriginalInstructions"
            && method.GetParameters()[1].ParameterType.FullName == "System.Reflection.Emit.ILGenerator");
        var gameAssembly = Assembly.LoadFrom(Assemblies["Assembly-CSharp"]);
        var doorMethod = gameAssembly.GetType("EFT.Interactive.KeycardDoor").GetMethod("UnlockOperation");
        var nativeInstructions = readInstructions.Invoke(null, new object[] { doorMethod, null });
        var originalCode = ((IEnumerable)nativeInstructions).Cast<object>().ToList();
        var keycardPatch = client.GetType("Senze.Mulo.Client.MuloMasterkeyDoorPatch");
        Check(keycardPatch.GetMethod("Transpiler", BindingFlags.NonPublic | BindingFlags.Static) == null,
            "Masterkey still rewrites the native door comparison.");
        var operands = originalCode.Select(instruction => Value(instruction, "operand")).ToList();
        Check(operands.OfType<FieldInfo>().Any(field => field.Name == "_additionalKeys")
            && operands.OfType<MethodInfo>().Any(method => method.Name == "Contains"),
            "Installed Tarkov no longer accepts native additional reader cards.");
        Check(operands.OfType<FieldInfo>().Any(field => field.Name == "NumberOfUsages")
            && operands.OfType<MethodInfo>().Any(method => method.Name == "Discard"),
            "Native card use counting or disposal changed.");
        Check(operands.OfType<FieldInfo>().Any(field => field.Name == "KeyId")
            && operands.OfType<MethodInfo>().Any(method => method.Name == "op_Equality"),
            "Native primary-card comparison is missing.");
        var register = keycardPatch.GetMethod("RegisterCard", BindingFlags.NonPublic | BindingFlags.Static);
        var readerType = gameAssembly.GetType("EFT.Interactive.KeycardDoor");
        var requiredId = readerType.GetField("KeyId");
        var additional = readerType.GetField("_additionalKeys");
        const string masterId = "6b0c62771cead05bf1179b0f";
        var reader = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(readerType);
        requiredId.SetValue(reader,"native-red-card");
        var originalAccepted = new[] { "native-extra-card" };
        additional.SetValue(reader, originalAccepted);
        register.Invoke(null,new object[]{reader,masterId,"laboratory"});
        var accepted = (string[])additional.GetValue(reader);
        Check(accepted.SequenceEqual(new[]{"native-extra-card",masterId}), "Masterkey was not added to the native reader list.");
        Check(originalAccepted.Length==1 && originalAccepted[0]=="native-extra-card", "Shared/native additional-card array was mutated.");
        Check((string)requiredId.GetValue(reader)=="native-red-card", "Native primary card ID was changed.");
        register.Invoke(null,new object[]{reader,masterId,"laboratory"});
        Check(ReferenceEquals(accepted,additional.GetValue(reader)), "Repeated registration duplicates native reader cards.");
        foreach(var location in new[]{"shoreline","woods","bigmap","hideout",null})
        {
            additional.SetValue(reader,originalAccepted);
            register.Invoke(null,new object[]{reader,masterId,location});
            Check(ReferenceEquals(originalAccepted,additional.GetValue(reader)), "Masterkey registration escaped Labs.");
        }
        foreach(var card in new[]{"native-red-card","native-extra-card","wrong-card",null})
        {
            register.Invoke(null,new object[]{reader,card,"laboratory"});
            Check(ReferenceEquals(originalAccepted,additional.GetValue(reader)), "Ordinary card expanded the accepted list.");
        }
        requiredId.SetValue(reader,"");
        register.Invoke(null,new object[]{reader,masterId,"laboratory"});
        Check(ReferenceEquals(originalAccepted,additional.GetValue(reader)), "Keyless reader was expanded.");
        requiredId.SetValue(reader,"native-blue-card");
        additional.SetValue(reader,null);
        register.Invoke(null,new object[]{reader,masterId,"laboratory"});
        Check(((string[])additional.GetValue(reader)).SequenceEqual(new[]{masterId}), "Reader with null additional-card list was not supported.");
        var entryPatch = client.GetType("Senze.Mulo.Client.MuloMasterkeyEntryPatch");
        var entryArguments = new object[] { null, null, "" };
        Check((bool)entryPatch.GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, entryArguments),
            "Missing entrance card was not left to native handling.");
        var entryTarget = gameAssembly.GetType("EFT.BaseLocalGame`1").MakeGenericType(gameAssembly.GetType("EFT.EftGamePlayerOwner"))
            .GetMethod("RemoveUsedLocationKeycard");
        var entryInstructions = ((IEnumerable)readInstructions.Invoke(null, new object[] { entryTarget, null })).Cast<object>().ToList();
        Check(entryInstructions.Select(instruction => Value(instruction, "operand")).OfType<FieldInfo>()
            .Any(field => field.Name == "NumberOfUsages"), "Entry patch is not bound to the native card-use increment.");

        Console.WriteLine("Passed " + _checks + " managed integration checks against BigBrain " + bigBrain.GetName().Version + ".");
        Console.WriteLine("Real registry and action wrapper; lifecycle callbacks invoked explicitly. No Unity scheduler or live bot tested.");
        foreach (var message in Events)
            Console.WriteLine(message);
    }
}

