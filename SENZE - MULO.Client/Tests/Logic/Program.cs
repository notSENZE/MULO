using Mono.Cecil;
using MoreBotsAPI;
using Senze.Mulo;
using Senze.Mulo.Prepatch;

var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    checks++;
}

Check(MuloPursuitRules.TryEnterRadius(100, 0, 0, -100, 0, 0, 22, out var entry) && Math.Abs(entry - 0.78f) < 0.0001f, "Straight pursuit did not stop at radius.");
Check(!MuloPursuitRules.TryEnterRadius(100, 0, 0, 20, 0, 0, 22, out _), "Outgoing segment entered radius.");
Check(!MuloPursuitRules.TryEnterRadius(100, 30, 0, -100, 0, 0, 22, out _), "Vertical separation was ignored.");
Check(MuloPursuitRules.TryEnterRadius(-30, 22, 0, 60, 0, 0, 22, out entry) && Math.Abs(entry - 0.5f) < 0.0001f, "Tangent entry failed.");
Check(!MuloPursuitRules.TryEnterRadius(30, 0, 0, 0, 0, 0, 22, out _), "Zero segment outside radius accepted.");
Check(MuloPursuitRules.TryEnterRadius(21, 0, 0, 0, 0, 0, 22, out entry) && entry == 0, "Inside radius failed.");
Check(!MuloPursuitRules.TryEnterRadius(100, 0, 0, -10, 0, 0, 22, out _), "Distant intersection beyond segment accepted.");
Check(MuloPursuitRules.ShouldSprint(41, false) && MuloPursuitRules.ShouldSprint(23, true), "Pursuit sprint not enabled.");
Check(!MuloPursuitRules.ShouldSprint(22, true) && !MuloPursuitRules.ShouldSprint(40, false), "Sprint boundary failed.");
Check(!MuloPursuitRules.CanRetarget(2, 3, 10), "Pursuit retargeted too early.");
Check(!MuloPursuitRules.CanRetarget(100, 3, 0), "Immobile pursuit continually replanned.");
Check(MuloPursuitRules.CanRetarget(3, 3, 3), "Progress-qualified pursuit could not replan.");

var night = new MuloConfig();
for (var hour = 0; hour < 24; hour++)
    Check(night.IsNight(hour) == (hour >= 20 || hour < 5), $"Incorrect night boundary at {hour}:00.");
night.NightStartHour = 1;
night.NightEndHour = 4;
Check(!night.IsNight(0) && night.IsNight(1) && night.IsNight(3) && !night.IsNight(4), "Non-wrapping night interval failed.");
night.NightEndHour = 1;
try
{
    night.Validate();
    throw new InvalidOperationException("Equal start/end hours were accepted.");
}
catch (ArgumentException) { checks++; }

var distanceConfig = new MuloConfig();
distanceConfig.Maps["woods"] = new MuloMapConfig();
distanceConfig.Validate();
Check(distanceConfig.Maps["woods"].SpawnMinDistance == 180f && distanceConfig.Maps["woods"].SpawnMaxDistance == 220f,
    "New maps do not use the agreed band around 180 metres.");
Check(MuloEncounterSettings.SpawnDelayMinSeconds == 75 && MuloEncounterSettings.SpawnDelayMaxSeconds == 90,
    "Spawn delay defaults changed.");
foreach (var invalidBand in new[] { (20f, 180f), (180f, 120f), (120f, 120f), (120f, 1001f), (float.NaN, 180f), (120f, float.PositiveInfinity) })
{
    distanceConfig.Maps["woods"].SpawnMinDistance = invalidBand.Item1;
    distanceConfig.Maps["woods"].SpawnMaxDistance = invalidBand.Item2;
    try { distanceConfig.Validate(); throw new InvalidOperationException("Invalid spawn band was accepted."); }
    catch (ArgumentException) { checks++; }
}
Check(typeof(MuloConfig).GetProperty("Encounter") == null, "Encounter times exposed in configuration.");
Check(typeof(MuloConfig).GetProperty("MasterkeyDropChancePercent") == null, "Reward chance exposed in configuration.");

var encounter = new MuloEncounterTiming(500f, 180f, 30f);
Check(encounter.ProtectedUntil == 680f && encounter.NextAttackAt == 710f, "Protection was not based on actual spawn.");
Check(!encounter.TryStartAttack(1000f, true), "Mulo attacked without a warning.");
encounter.Warn(550f);
Check(!encounter.TryStartAttack(679.99f, true), "A firing opportunity bypassed protection.");
Check(!encounter.TryStartAttack(709.99f, true), "The first attack delay was bypassed.");
Check(!encounter.TryStartAttack(710f, false), "The timer forced an attack without a shot.");
Check(encounter.TryStartAttack(710f, true), "A legitimate first attack was blocked.");
Check(!encounter.AttackExpired(715.99f) && encounter.AttackExpired(716f), "Attack duration boundary failed.");
encounter.FinishAttack(716f, 45f);
Check(!encounter.AttackStarted && encounter.CompletedAttacks == 1 && encounter.NextAttackAt == 761f,
    "First attack did not enter the next preparation cycle.");
Check(!encounter.TryStartAttack(760.99f, true), "Reattack preparation was bypassed.");
Check(encounter.TryStartAttack(761f, true), "A second attack could not begin.");
encounter.FinishAttack(763f, 90f);
Check(encounter.CompletedAttacks == 2 && encounter.NextAttackAt == 853f, "Second cycle did not reset its deadline.");
Check(!encounter.SearchUrgent(882.99f) && encounter.SearchUrgent(883f), "Missed attack window did not request active search.");
Check(!encounter.TryStartAttack(900f, false), "Urgent search forced a shot without perception.");
Check(encounter.TryStartAttack(901f, true), "A later valid opportunity could not start the third cycle.");
var lateWarning = new MuloEncounterTiming(500f, 180f, 30f);
lateWarning.Warn(1000f);
Check(lateWarning.NextAttackAt == 1030f && !lateWarning.TryStartAttack(1029.99f, true), "Late voice did not preserve thirty seconds.");
lateWarning.Warn(1020f);
Check(lateWarning.NextAttackAt == 1030f, "Repeated warning shifted the deadline.");
Check(lateWarning.TryStartAttack(1030f, true), "Late-warning attack remained permanently blocked.");
var noAttack = new MuloEncounterTiming(0f, 240f, 120f);
noAttack.FinishAttack(500f, 45f);
Check(noAttack.CompletedAttacks == 0 && noAttack.NextAttackAt == 360f, "Finishing an inactive attack corrupted timing.");
var trapBudget = new MuloTrapBudget();
Check(trapBudget.CanPlant(0f, 0), "The first trap is unavailable.");
for (var placed = 1; placed <= 10; placed++)
{
    var placedAt = placed * 100f;
    trapBudget.RecordPlacement(placedAt);
    Check(!trapBudget.CanPlant(placedAt + 59.9f, placed), "Trap cooldown was bypassed.");
    Check(trapBudget.CanPlant(placedAt + 60f, placed) == (placed < 10), "Trap budget or cooldown boundary is incorrect.");
}
Check(!trapBudget.CanPlant(100000f, 10), "Mulo can plant a eleventh trap after the cooldown.");

Check(!MuloStalkingDistance.SegmentStaysOutside(0f, 0f, -30f, 0f, 30f, 0f, 20f),
    "Safe endpoints incorrectly allowed a route through the player.");
Check(MuloStalkingDistance.SegmentStaysOutside(0f, 0f, -30f, 20f, 30f, 20f, 20f),
    "A tangent path at minimum stalking distance was rejected.");
Check(!MuloStalkingDistance.SegmentStaysOutside(0f, 0f, -30f, 19.9f, 30f, 19.9f, 20f),
    "A route inside the stalking distance was accepted.");
Check(MuloStalkingDistance.SegmentStaysOutside(0f, 0f, 22f, 0f, 22f, 0f, 20f),
    "A stationary safe endpoint was rejected.");
Check(!MuloStalkingDistance.SegmentStaysOutside(0f, 0f, 19f, 0f, 19f, 0f, 20f),
    "A stationary unsafe endpoint was accepted.");
Check(MuloStalkingDistance.SegmentStaysOutside(0f, 0f, 10f, 0f, 30f, 0f, 10f),
    "Outward retreat from an already close position was blocked.");
var retreatX = 10.333f;
var retreatZ = 6.225f;
var retreatRadius = MathF.Sqrt(retreatX * retreatX + retreatZ * retreatZ);
Check(MuloStalkingDistance.SegmentStaysOutside(0f, 0f, retreatX, retreatZ,
    retreatX * 2f, retreatZ * 2f, retreatRadius),
    "Float rounding blocked an outward retreat from an oblique close position.");
Check(!MuloStalkingDistance.SegmentStaysOutside(0f, 0f, retreatX, retreatZ,
    0f, 0f, retreatRadius), "Retreat tolerance allowed an inward route.");
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(args[0], "EscapeFromTarkov_Data", "Managed", "Assembly-CSharp.dll"));
var enumType = game.MainModule.GetType("EFT.WildSpawnType");
var nativeTimedSpawn = game.MainModule.GetType("BossSpawnScenario").Methods.Single(method => method.Name == "ActivateWavesAfterGameStarted");
Check(nativeTimedSpawn.Body.Instructions.Any(instruction => instruction.Operand is MethodReference method
    && method.DeclaringType.FullName == "System.TimeSpan" && method.Name == "FromSeconds"),
    "The installed native boss-wave timer no longer uses seconds.");
var nativeCoverSearch = game.MainModule.GetType("CoverFindGraphFunc").Methods.Single(method => method.Name == "GetClosestPoint");
Check(nativeCoverSearch.Body.Instructions.Any(instruction => instruction.Operand is MethodReference method
    && method.Name == "GetClosestPoint" && method.DeclaringType.Name == "CoverFindGraphFunc"),
    "The installed cover search fallback contract changed; review predicate handling before using returned covers.");
Check(!enumType.Fields.Any(field => field.HasConstant && Convert.ToInt32(field.Constant) == 947321), "Mulo's enum collides with the game.");
var originalCount = enumType.Fields.Count;
var patchTarget = game;
WildSpawnTypePatch.Patch(ref patchTarget);
var added = enumType.Fields.Single(field => field.Name == "mulo");
Check(Convert.ToInt32(added.Constant) == 947321 && enumType.Fields.Count == originalCount + 1, "Prepatch registered the wrong enum.");
var menuEnvironment = game.MainModule.GetType("EFT.EEnvironmentUIType");
Check(menuEnvironment.Fields.Any(field => field.Name == "MuloEnvironmentUiType" && Convert.ToInt32(field.Constant) == MuloIdentity.MenuEnvironmentType), "Mulo is absent from the native environment enum.");
Check(menuEnvironment.Fields.Any(field => field.Name == "FactoryEnvironmentUiType") && menuEnvironment.Fields.Any(field => field.Name == "WoodEnvironmentUiType"), "Stock menu choices were replaced.");
var registration = CustomWildSpawnTypeManager.GetCustomWildSpawnTypeDict()[947321];
Check(registration.ScavRole == "Boss" && registration.IsBoss && registration.CountAsBossForStatistics == true, "Mulo is not classified as a boss.");
Check(registration.BaseBrain == Convert.ToInt32(enumType.Fields.Single(field => field.Name == "bossPartisan").Constant), "Mulo uses the wrong native brain.");
try
{
    WildSpawnTypePatch.Patch(ref patchTarget);
    throw new InvalidOperationException("The enum collision guard failed.");
}
catch (InvalidOperationException exception) when (exception.Message.Contains("already in use")) { checks++; }

using var client = AssemblyDefinition.ReadAssembly(args[1]);
var bossSpawnType = game.MainModule.GetType("BotBossSpawn");
var spawnMethod = bossSpawnType.Methods.Single(method => method.Name == "Spawn");
var spawnStateMachine = (TypeReference)spawnMethod.CustomAttributes.Single(attribute =>
    attribute.AttributeType.Name == "AsyncStateMachineAttribute").ConstructorArguments[0].Value;
var spawnBody = spawnStateMachine.Resolve().Methods.Single(method => method.Name == "MoveNext").Body;
Check(spawnBody.Instructions.Any(instruction => instruction.Operand is MethodReference method
    && method.DeclaringType.Name == "BotBossSpawn" && method.Name == "TrySpawn"),
    "The native boss lifecycle no longer calls the patched spawn selection.");
var relativeSpawnPatch = client.MainModule.GetType("Senze.Mulo.Client.MuloRelativeSpawnPatch");
var spawnBinding = relativeSpawnPatch.CustomAttributes.Single(attribute => attribute.AttributeType.FullName == "HarmonyLib.HarmonyPatch");
Check(((TypeReference)spawnBinding.ConstructorArguments[0].Value).FullName == "BotBossSpawn"
    && (string)spawnBinding.ConstructorArguments[1].Value == "TrySpawn",
    "Relative spawning is attached to the generic bot route instead of the native boss route.");
var brain = client.MainModule.GetType("Senze.Mulo.Client.MuloBrain");
Check(brain.BaseType.Name == "BaseBrain", "Mulo still inherits the automatic Partisan strategy.");
Check(client.MainModule.GetType("Senze.Mulo.Client.MuloTrapLayer") == null, "Traps are active in the isolated core.");
var coreLayer = client.MainModule.GetType("Senze.Mulo.Client.MuloCoreLayer");
Check(coreLayer.BaseType.Name == "CustomLayer", "Core does not use the BigBrain layer contract.");
foreach (var actionName in new[] { "MuloMoveAction", "MuloObserveAction", "MuloPrepareAction", "MuloFireAction" })
    Check(client.MainModule.GetType("Senze.Mulo.Client." + actionName).BaseType.Name == "CustomLogic", "Core action does not use BigBrain: " + actionName);
var nativeConstructors = brain.Methods.Where(method => method.IsConstructor).SelectMany(method => method.Body.Instructions)
    .Where(instruction => instruction.Operand is MethodReference method && method.Name == ".ctor")
    .Select(instruction => ((MethodReference)instruction.Operand).DeclaringType.Name).ToList();
Check(!nativeConstructors.Any(name => name.StartsWith("Partisan")), "Stock Partisan layers were reintroduced into Mulo's brain.");
var plugin = client.MainModule.GetType("Senze.Mulo.Client.Plugin");
var pluginMetadata = plugin.CustomAttributes.Single(attribute => attribute.AttributeType.FullName == "BepInEx.BepInPlugin");
Check((string)pluginMetadata.ConstructorArguments[1].Value == "Senze - Mulo", "The BepInEx display name is incorrect.");
var playerType = game.MainModule.GetType("EFT.Player");
var sprintIterator = playerType.NestedTypes.Single(type => type.Name == "CG_Sprint");
Check(sprintIterator.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
    .Any(instruction => instruction.Operand is MethodReference method && method.Name == "CalculateMovementVolumeDefaultMultiplier"),
    "The installed sprint audio no longer uses the patched movement-volume method.");
foreach (var type in client.MainModule.Types)
{
    foreach (var patch in type.CustomAttributes.Where(attribute => attribute.AttributeType.FullName == "HarmonyLib.HarmonyPatch" && attribute.ConstructorArguments.Count >= 2))
    {
        var target = (TypeReference)patch.ConstructorArguments[0].Value;
        var methodName = (string)patch.ConstructorArguments[1].Value;
        if (target.Scope.Name != "Assembly-CSharp")
            continue;
        var targetType = game.MainModule.GetType(target.GetElementType().FullName);
        var candidates = targetType.Methods.Where(member => member.Name == methodName);
        if (patch.ConstructorArguments.Count > 2)
        {
            var signature = ((CustomAttributeArgument[])patch.ConstructorArguments[2].Value)
                .Select(argument => ((TypeReference)argument.Value).FullName).ToArray();
            candidates = candidates.Where(member => member.Parameters.Select(parameter => parameter.ParameterType.FullName).SequenceEqual(signature));
        }
        var method = candidates.Single();
        foreach (var handler in type.Methods.Where(member => member.Name is "Prefix" or "Postfix"))
        {
            foreach (var parameter in handler.Parameters)
            {
                if (parameter.Name.StartsWith("____"))
                {
                    var field = parameter.Name[3..];
                    Check(targetType.Fields.Any(member => member.Name == field), $"Missing Harmony field {target.FullName}.{field}");
                }
                else if (!parameter.Name.StartsWith("__"))
                {
                    Check(method.Parameters.Any(member => member.Name == parameter.Name), $"Missing Harmony parameter {target.FullName}.{methodName}({parameter.Name})");
                }
            }
        }
    }
}

var observation = new MuloStationaryObservation(100f, 0f, 0f, 0f, 15f);
observation.Update(114f, 0f, 0f, 0f);
Check(!observation.ApproachRequested, "Warning approach started before stationary threshold.");
observation.Update(115f, 25f, 0f, 0f);
Check(observation.ApproachRequested, "Warning approach did not start at threshold within fifteen metres.");
observation.Update(116f, 26f, 0f, 0f);
Check(observation.ApproachRequested && observation.StationarySeconds == 0f,
    "Player movement cancelled an already qualified warning approach.");
var movingObservation = new MuloStationaryObservation(0f, 0f, 0f, 0f, 15f);
movingObservation.Update(14f, 26f, 0f, 0f);
movingObservation.Update(28f, 52f, 0f, 0f);
Check(!movingObservation.ApproachRequested, "Separate stationary intervals incorrectly accumulated.");
movingObservation.Update(43f, 52f, 0f, 0f);
Check(movingObservation.ApproachRequested, "Stationary observation failed after movement stopped.");

var unfired = new MuloEncounterTiming(0f, 180f, 30f);
unfired.Warn(100f);
Check(unfired.TryStartAttack(210f, true), "Failed to enter unfired attack test.");
unfired.CancelUnfiredAttack(216f);
Check(unfired.CompletedAttacks == 0 && !unfired.AttackStarted,
    "An unfired attempt counted as a completed attack.");
Check(!unfired.ReadyToAttack(217.99f) && unfired.ReadyToAttack(218f),
    "Unfired attack incorrectly imposed a full preparation interval.");
Check(unfired.SearchUrgent(218f), "Unfired attack did not resume active sightline search.");
Check(unfired.TryStartAttack(218f, true), "Unfired attack prevented a later valid opportunity.");
unfired.FinishAttack(220f, 45f);
Check(unfired.CompletedAttacks == 1 && unfired.NextAttackAt == 265f,
    "A real attack lost its full preparation interval after a missed attempt.");
Check(!unfired.SearchUrgent(265f), "Missed-attempt urgency leaked into the next real cycle.");

var defensiveTiming = new MuloEncounterTiming(0f, 180f, 30f);
defensiveTiming.Warn(100f);
Check(defensiveTiming.DefensiveReady(1f), "Initial protection still blocks defence eligibility.");
Check(defensiveTiming.TryStartAttack(210f, true), "Defence setup attack failed.");
defensiveTiming.FinishAttack(212f, 90f);
Check(!defensiveTiming.TryStartDefensiveAttack(213.99f, true), "Defence retry interval was bypassed.");
Check(!defensiveTiming.TryStartDefensiveAttack(214f, false), "Defence ignored native threat/shot checks.");
Check(defensiveTiming.TryStartDefensiveAttack(214f, true), "Confirmed incoming threat was blocked by preparation.");
Check(!defensiveTiming.TryStartDefensiveAttack(214f, true), "Defence started twice during the same burst.");
defensiveTiming.FinishAttack(215f, 45f);
Check(defensiveTiming.CompletedAttacks == 2 && defensiveTiming.NextAttackAt == 260f,
    "Defence did not return to normal preparation after firing.");
Check(MuloStalkingDistance.InForwardSector(1f, 0f, 0f, 30f), "A lateral position was rejected.");
Check(MuloStalkingDistance.InForwardSector(1f, 0f, 30f, 0f), "A forward position was rejected.");
Check(!MuloStalkingDistance.InForwardSector(1f, 0f, -30f, 0f), "A trailing position remained eligible.");
Check(MuloStalkingDistance.InForwardSector(0f, 0f, -30f, 0f), "Unknown travel direction blocked all positions.");
Check(!MuloStalkingDistance.InForwardSector(0f, -1f, 0f, 30f), "Rotated trailing direction was accepted.");

var stalledMove = new MuloMoveProgress(0f, 0f, 0f, 20f, 0f, 0f, 1.5f);
Check(stalledMove.Update(5.99f, 0f, 0f, 0f, false) == MuloMoveResult.Running, "Stationary movement timed out too early.");
Check(stalledMove.Update(6f, 0f, 0f, 0f, false) == MuloMoveResult.Blocked, "Stationary movement did not time out.");
var doorMove = new MuloMoveProgress(0f, 0f, 0f, 20f, 0f, 0f, 1.5f);
doorMove.Update(0f, 0f, 0f, 0f, true);
Check(doorMove.Update(6f, 0f, 0f, 0f, true) == MuloMoveResult.Running, "Door interaction did not receive its bounded allowance.");
Check(doorMove.Update(12f, 0f, 0f, 0f, true) == MuloMoveResult.Blocked, "Door wait can continue indefinitely.");
var advancingMove = new MuloMoveProgress(0f, 0f, 0f, 20f, 0f, 0f, 1.5f);
advancingMove.Update(0f, 0f, 0f, 0f, false, 20f);
Check(advancingMove.Update(4f, 3f, 0f, 0f, false, 17f) == MuloMoveResult.Running
    && advancingMove.Update(9f, 3f, 0f, 0f, false, 17f) == MuloMoveResult.Running,
    "Actual route progress failed to refresh the movement deadline.");
var oscillatingMove = new MuloMoveProgress(0f, 0f, 0f, 20f, 0f, 0f, 1.5f);
oscillatingMove.Update(0f, 0f, 0f, 0f, false, 20f);
oscillatingMove.Update(3f, 1f, 0f, 0f, false, 20f);
Check(oscillatingMove.Update(6f, -1f, 0f, 0f, false, 20f) == MuloMoveResult.Blocked,
    "Position oscillation hid a lack of route progress.");
var floorMove = new MuloMoveProgress(0f, 0f, 0f, 0f, 4f, 0f, 1.5f);
Check(floorMove.Update(1f, 0f, 0f, 0f, false) == MuloMoveResult.Running, "Another floor counted as arrival.");
Check(floorMove.Update(2f, 0f, 4f, 0f, false) == MuloMoveResult.Arrived, "True three-dimensional arrival was missed.");

var lostPathMove = new MuloMoveProgress(0f, 0f, 0f, 20f, 0f, 0f, 1.5f);
lostPathMove.Update(0f, 0f, 0f, 0f, false, 20f);
lostPathMove.Update(3f, 2f, 0f, 0f, false);
Check(lostPathMove.Update(6f, 4f, 0f, 0f, false) == MuloMoveResult.Blocked,
    "Lost path was hidden by unrelated position changes.");
Check(client.MainModule.GetType("Senze.Mulo.Client.MuloPursuitSprintPatch") == null,
    "Movement still depends on the global sprint bookkeeping patch.");

var completedDoor = new MuloMoveProgress(0f, 0f, 0f, 20f, 0f, 0f, 1.5f);
completedDoor.Update(0f, 0f, 0f, 0f, false, 20f);
completedDoor.Update(2f, 0f, 0f, 0f, true);
Check(completedDoor.Update(10f, 0f, 0f, 0f, false, 20f) == MuloMoveResult.Running,
    "Completed door interaction incorrectly counted as stalled travel.");
var wallSeparated = new MuloMoveProgress(0f, 0f, 0f, 1f, 0f, 0f, 1.5f);
Check(wallSeparated.Update(1f, 0f, 0f, 0f, false, 8f) == MuloMoveResult.Running,
    "Euclidean proximity ignored the remaining route around an obstacle.");

var firstDefence = new MuloEncounterTiming(0f, 180f, 30f);
firstDefence.Warn(100f);
Check(!firstDefence.TryStartDefensiveAttack(210f, false), "Initial defence ignored the native threat/shot condition.");
Check(firstDefence.TryStartDefensiveAttack(210f, true), "A real threat after the first firing deadline remained blocked before the first shot.");

var deferredSearch = new MuloPositionSearch(36);
var visitedCandidates = new HashSet<int>();
for (var round = 0; round < 8; round++)
{
    for (var offset = 0; offset < 5; offset++) visitedCandidates.Add(deferredSearch.IndexAt(offset));
    deferredSearch.ResumeAfter(deferredSearch.IndexAt(4));
}
Check(visitedCandidates.Count == 36 && deferredSearch.NextIndex == 4,
    "Repeated bounded searches starved later position candidates.");
deferredSearch.Reset();
Check(deferredSearch.NextIndex == 0, "A successful move did not reset the position search.");
var defensiveProbe = new MuloEncounterTiming(0f, 180f, 30f);
defensiveProbe.Warn(100f);
defensiveProbe.TryStartAttack(210f, true);
defensiveProbe.FinishAttack(212f, 90f);
Check(!defensiveProbe.DefensiveReady(213f) && !defensiveProbe.DefensiveReady(213.99f),
    "Preparation can interrupt movement while defensive fire is still blocked.");
Check(defensiveProbe.DefensiveReady(214f) && !defensiveProbe.AttackStarted && defensiveProbe.NextAttackAt == 302f,
    "Defensive eligibility query mutated the attack state.");

var earlyDefence = new MuloEncounterTiming(100f, 180f, 120f);
Check(!earlyDefence.TryStartAttack(101f, true), "Unwarned regular attack bypassed protection.");
Check(!earlyDefence.TryStartDefensiveAttack(101f, false), "Early defence ignored threat and shot checks.");
Check(earlyDefence.TryStartDefensiveAttack(101f, true), "Incoming player fire could not bypass initial protection before voice.");
Check(!earlyDefence.TryStartDefensiveAttack(101f, true), "Defence started twice.");
earlyDefence.FinishAttack(102f, 20f);
Check(earlyDefence.NextAttackAt == 400f, "Early defensive fire shortened the first planned attack deadline.");
Check(!earlyDefence.DefensiveReady(103.99f) && earlyDefence.DefensiveReady(104f), "Defensive retry boundary changed.");
Check(!earlyDefence.ReadyToAttack(1000f), "Defensive fire silently waived the regular warning requirement.");
var defenceAfterLateVoice = new MuloEncounterTiming(0f, 180f, 30f);
defenceAfterLateVoice.Warn(1000f);
Check(defenceAfterLateVoice.TryStartDefensiveAttack(1001f, true), "A late voice blocked real defensive fire.");
defenceAfterLateVoice.FinishAttack(1002f, 20f);
Check(defenceAfterLateVoice.NextAttackAt == 1030f && !defenceAfterLateVoice.ReadyToAttack(1029.99f),
    "Defensive fire shortened the regular warning separation.");
Check(MuloEncounterSettings.ReattackMinSeconds == 20 && MuloEncounterSettings.ReattackMaxSeconds == 45,
    "Reattack defaults do not match the agreed interval.");

var bulletEvent = game.MainModule.GetType("EFT.BotMemory").Events.Single(member => member.Name == "OnBulletNear");
Check(bulletEvent.EventType.FullName == "System.Action`2<EFT.BotOwner,EFT.IPlayer>",
    "Native incoming-fire event signature changed.");
var hitMethod = game.MainModule.GetType("EFT.BotMemory").Methods.Single(method => method.Name == "GetHitInner");
Check(hitMethod.Body.Instructions.Any(instruction => instruction.Operand is MethodReference method && method.Name == "SetUnderFire"),
    "Native hits no longer publish the incoming-fire path.");

var heldCover = new MuloCoverHold();
Check(heldCover.Update(0f, true, false, false, false, false, 0) == MuloCoverDecision.Inactive,
    "Unselected cover became active.");
heldCover.Begin(3);
for (var second = 0; second < 30; second++)
    Check(heldCover.Update(second, true, false, false, false, false, 3) == MuloCoverDecision.Hold,
        "Protected cover left without an attack opportunity or a new hit.");
Check(heldCover.Update(30f, true, false, true, false, false, 3) == MuloCoverDecision.Hold,
    "A due firing slot instantly discarded protected cover.");
Check(heldCover.Update(35.99f, true, false, true, false, false, 3) == MuloCoverDecision.Hold
    && heldCover.Update(36f, true, false, true, false, false, 3) == MuloCoverDecision.NoShot,
    "Unproductive cover was either left too early or kept forever.");
heldCover.Begin(3);
Check(heldCover.Update(40f, true, true, true, false, false, 3) == MuloCoverDecision.Shoot,
    "A valid firing opportunity from protected cover was ignored.");
Check(heldCover.Update(41f, true, true, true, false, false, 4) == MuloCoverDecision.Hit,
    "An actual new hit did not invalidate held cover before another attack.");
heldCover.Begin(4);
Check(heldCover.Update(50f, false, false, false, false, false, 4) == MuloCoverDecision.Hold,
    "Transient loss of screening discarded cover immediately.");
Check(heldCover.Update(50.74f, false, false, false, false, false, 4) == MuloCoverDecision.Hold
    && heldCover.Update(50.75f, false, false, false, false, false, 4) == MuloCoverDecision.Exposed,
    "A sustained player flank did not invalidate cover.");
heldCover.Begin(4);
heldCover.Update(60f, false, false, false, false, false, 4);
heldCover.Update(60.5f, true, false, false, false, false, 4);
Check(heldCover.Update(61f, false, false, false, false, false, 4) == MuloCoverDecision.Hold,
    "Regained screening did not reset the exposure grace period.");
Check(heldCover.Update(62f, true, false, false, false, true, 4) == MuloCoverDecision.TooFar,
    "Held cover prevented following a departing player.");
Check(heldCover.Update(63f, true, false, false, true, false, 4) == MuloCoverDecision.TooClose,
    "The player could approach indefinitely without retreat or fire.");
Check(heldCover.Update(64f, false, true, true, true, false, 4) == MuloCoverDecision.Shoot,
    "A movement distance goal prevented viable point-blank defence.");
heldCover.Begin(4);
heldCover.Update(70f, true, false, true, false, false, 4);
heldCover.Update(74f, true, true, true, false, false, 4);
Check(heldCover.Update(78f, true, false, true, false, false, 4) == MuloCoverDecision.Hold,
    "Regained shot opportunity failed to reset the unproductive-cover timer.");
heldCover.End();
Check(!heldCover.Active && heldCover.Update(100f, false, false, true, false, false, 4) == MuloCoverDecision.Inactive,
    "A completed move/fire transition retained active cover state.");
heldCover.Begin(4);
heldCover.RecordFailedAim();
Check(heldCover.Update(110f, true, true, true, false, false, 4) == MuloCoverDecision.NoShot,
    "Native shootability kept a cover position despite a completed failed aiming attempt.");
Check(heldCover.Update(111f, true, true, true, false, false, 5) == MuloCoverDecision.Hit,
    "An aiming failure masked a new incoming hit.");
heldCover.Begin(5);
Check(heldCover.Update(112f, true, true, true, false, false, 5) == MuloCoverDecision.Shoot,
    "An earlier aiming failure leaked into a new cover position.");

var preciseCoverMove = new MuloMoveProgress(0f, 0f, 0f, 10f, 0f, 0f, 0.5f);
Check(preciseCoverMove.Update(1f, 8.6f, 0f, 0f, false, 1.4f) == MuloMoveResult.Running,
    "Cover movement stopped outside the selected small cover point.");
Check(preciseCoverMove.Update(2f, 9.6f, 0f, 0f, false, 0.4f) == MuloMoveResult.Arrived,
    "Precise cover movement never arrived at the native reach distance.");

var smokePolicy = new MuloSmokePolicy();
Check(!smokePolicy.CanObserve(0f, false, 30f, false, false), "Smoke ignored stationary observation.");
Check(!smokePolicy.CanObserve(0f, true, 19f, false, false)
    && !smokePolicy.CanObserve(0f, true, 41f, false, false), "Smoke ignored the encounter distance band.");
Check(!smokePolicy.CanObserve(0f, true, 30f, true, false)
    && !smokePolicy.CanObserve(0f, true, 30f, false, true), "Observation throw interrupted combat.");
Check(smokePolicy.CanObserve(0f, true, 30f, false, false), "Initial observation smoke blocked.");
smokePolicy.ObservationAttempted(0f);
Check(!smokePolicy.CanObserve(9.99f, true, 30f, false, false)
    && smokePolicy.CanObserve(10f, true, 30f, false, false), "Failed throws were retried every frame.");
smokePolicy.ObservationAttempted(10f);
smokePolicy.ObservationAttempted(20f);
Check(!smokePolicy.CanObserve(100f, true, 30f, false, false), "Observation attempts are unbounded.");
var successfulSmoke = new MuloSmokePolicy();
successfulSmoke.ObservationCompleted();
Check(!successfulSmoke.CanObserve(100f, true, 30f, false, false), "Confirmed observation throw repeated.");
Check(!successfulSmoke.CanEmergency(0f, false, true)
    && !successfulSmoke.CanEmergency(0f, true, false), "Emergency smoke did not require an evasive response to fire.");
Check(successfulSmoke.CanEmergency(0f, true, true), "Initial evasive smoke blocked.");
successfulSmoke.EmergencyCompleted(0f);
Check(!successfulSmoke.CanEmergency(7.99f, true, true)
    && successfulSmoke.CanEmergency(8f, true, true), "Smoke cooldown boundary failed.");
successfulSmoke.EmergencyCompleted(30f);
successfulSmoke.EmergencyCompleted(60f);
Check(successfulSmoke.CanEmergency(90f, true, true) && successfulSmoke.EmergencyUses == 3,
    "Emergency smoke remained capped after three uses.");
var unavailableSmoke = new MuloSmokePolicy();
unavailableSmoke.EmergencyFailed(0f);
Check(!unavailableSmoke.CanEmergency(9.99f, true, true)
    && unavailableSmoke.CanEmergency(10f, true, true) && unavailableSmoke.EmergencyUses == 0,
    "Missing smoke resources caused unbounded retries or consumed a charge.");
for (var use = 3; use < 20; use++)
{
    Check(successfulSmoke.CanEmergency(use * 30f, true, true), "Later emergency use blocked despite completed cooldown.");
    successfulSmoke.EmergencyCompleted(use * 30f);
}

var emergencyMethod = client.MainModule.GetType("Senze.Mulo.Client.MuloSmoke").Methods.Single(method => method.Name == "UpdateEmergency");
Check(!emergencyMethod.Body.Instructions.Any(instruction => instruction.Operand is MethodReference method
    && (method.DeclaringType.Name == "ItemManipulator" || method.Name == "FindGrenade" || method.Name == "GrenadeCount"
        || method.Name == "get_InventoryController")),
    "Emergency smoke still requires or consumes inventory items.");
Check(!emergencyMethod.Body.Instructions.Any(instruction => instruction.Operand is MethodReference method
    && method.DeclaringType.Name == "Player" && method.Name == "ThrowGrenade"),
    "Animation-free smoke risks discarding the equipped weapon through Player.ThrowGrenade.");

var pendingThrow = new MuloSmokePolicy();
Check(pendingThrow.ShouldDriveObservation(false, false), "A fresh native throw could not start.");
Check(pendingThrow.ShouldDriveObservation(true, true) && !pendingThrow.ObservationSettled(true, true),
    "Native animation was mistaken for a finished throw.");
Check(!pendingThrow.ShouldDriveObservation(true, false) && pendingThrow.ObservationSettled(true, false),
    "The update would restart another throw after native EndAll without a completion event.");
pendingThrow.ObservationCompleted();
Check(!pendingThrow.ShouldDriveObservation(true, true) && !pendingThrow.ObservationSettled(true, true),
    "A spawned grenade either restarted throwing or skipped hands recovery.");
Check(!pendingThrow.ShouldDriveObservation(false, false) && pendingThrow.ObservationSettled(false, false),
    "A synchronous spawn/completion was ignored because the started flag was not sampled.");
Check(!pendingThrow.CanObserve(100f, true, 30f, false, false),
    "Physical grenade confirmation did not lock observation use.");
var grenadeHands = game.MainModule.GetType("EFT.Player/BaseGrenadeHandsController");
var physicalSpawn = grenadeHands.Methods.Single(method => method.Name == "CreateAndRegisterGrenade");
Check(physicalSpawn.IsPublic && physicalSpawn.ReturnType.FullName == "EFT.Grenade",
    "Physical grenade spawn binding changed.");
Check(grenadeHands.Methods.Single(method => method.Name == "ThrowGrenade").Body.Instructions.Any(instruction =>
    instruction.Operand is MethodReference method && method.Name == "CreateAndRegisterGrenade"),
    "The native throw no longer reaches physical grenade creation.");
Check(pendingThrow.EmergencyWait(100f) == 0f, "Unused emergency cooldown reported a wait.");

var delayedSmoke = new MuloSmokePolicy();
Check(!delayedSmoke.EmergencyReady(100f, true, 10f), "Unarmed smoke became ready.");
delayedSmoke.ArmEmergency(100f, 1.5f);
Check(!delayedSmoke.EmergencyReady(100f, true, 10f)
    && !delayedSmoke.EmergencyReady(101.49f, true, 10f), "Smoke bypassed its movement delay.");
Check(delayedSmoke.EmergencyReady(101.5f, true, 1f), "Smoke was not ready at the delay boundary.");
Check(!delayedSmoke.EmergencyReady(102f, false, 10f)
    && !delayedSmoke.EmergencyReady(102f, true, 0.99f), "Stationary or blocked bot emitted retreat smoke.");
delayedSmoke.CancelEmergency();
Check(!delayedSmoke.EmergencyReady(110f, true, 10f) && delayedSmoke.EmergencyUses == 0,
    "Cancelled evasion retained a delayed emission or consumed a use.");
delayedSmoke.ArmEmergency(110f, 2f);
Check(!delayedSmoke.EmergencyReady(111.99f, true, 10f)
    && delayedSmoke.EmergencyReady(112f, true, 10f), "Two-second smoke delay boundary failed.");
delayedSmoke.EmergencyCompleted(112f);
Check(!delayedSmoke.EmergencyPending && !delayedSmoke.CanEmergency(119.99f, true, true)
    && delayedSmoke.CanEmergency(120f, true, true), "Movement delay changed the eight-second emission cooldown.");
delayedSmoke.ArmEmergency(142f, 1f);
Check(delayedSmoke.EmergencyReady(143f, true, 10f), "One-second smoke delay boundary failed.");
delayedSmoke.EmergencyFailed(143f);
Check(!delayedSmoke.EmergencyPending && delayedSmoke.EmergencyUses == 1,
    "Missing emission resources retained a pending cloud or advanced its use count.");

Check(!MuloRetreatRules.HasWithdrawn(2.99f, true), "Retreat ended before a meaningful displacement.");
Check(MuloRetreatRules.HasWithdrawn(3f, true), "Screened withdrawal could not finish.");
Check(!MuloRetreatRules.HasWithdrawn(9.99f, false) && MuloRetreatRules.HasWithdrawn(10f, false), "Open withdrawal did not finish at displacement boundary.");
Check(!MuloRetreatRules.ShouldStart(true, true, false, true, false), "Hit restarted an existing retreat.");
Check(!MuloRetreatRules.ShouldStart(true, false, true, true, false), "Hit starved the counterfire attempt.");
Check(MuloRetreatRules.ShouldStart(true, false, false, true, true), "Actual hit in screened cover was ignored.");
Check(!MuloRetreatRules.ShouldStart(true, false, false, false, true), "Near fire forced abandonment of screened cover.");
Check(MuloRetreatRules.ShouldStart(true, false, false, false, false), "Exposed new contact did not request retreat.");
Check(MuloMenuRules.ShouldStartMusic(true, false, false), "Menu activation did not request playback.");
Check(!MuloMenuRules.ShouldStartMusic(true, false, true), "Pending playback was restarted every frame.");
Check(!MuloMenuRules.ShouldStartMusic(true, true, false), "Listener pause was bypassed.");
Check(!MuloMenuRules.ShouldStartMusic(false, false, false), "Playback started outside menu.");
Check(MuloMenuRules.MusicGain(100, 0, -80) == 0f, "Menu music bypassed overall mute.");
Check(Math.Abs(MuloMenuRules.MusicGain(35, 10, 0) - 0.35f) < 0.0001f, "Menu volume gain incorrect.");
Check(Math.Abs(MuloMenuRules.MusicGain(100, 4, -20) - 0.1f) < 0.0001f, "Overall decibel mapping incorrect.");
Check(MuloMenuRules.MusicGain(0, 10, 0) == 0f, "Menu volume zero was not silent.");
MuloMenuRules.VisibleArea(16f / 9f, 16f / 9f, out var menuWidth, out var menuHeight);
Check(menuWidth == 1f && menuHeight == 1f, "16:9 menu was cropped.");
MuloMenuRules.VisibleArea(16f / 9f, 21f / 9f, out menuWidth, out menuHeight);
Check(menuWidth == 1f && Math.Abs(menuHeight - 16f / 21f) < 0.0001f, "Ultrawide menu crop distorted image.");
MuloMenuRules.VisibleArea(16f / 9f, 4f / 3f, out menuWidth, out menuHeight);
Check(Math.Abs(menuWidth - 0.75f) < 0.0001f && menuHeight == 1f, "4:3 menu crop distorted image.");
Check(game.MainModule.GetType("EFT.UI.GUISounds").Fields.Any(field => field.Name == "audioSource_3" && field.FieldType.Name == "AudioSource"), "Native music source contract changed.");

var compromised = new MuloEncounterTiming(0f, 180f, 120f);
compromised.Engage(5f);
Check(compromised.Engaged && !compromised.Warned && compromised.ReadyToAttack(5f), "Player fire did not bypass initial encounter gates.");
compromised.Warn(6f);
Check(!compromised.Warned && compromised.ReadyToAttack(6f), "Late warning restored a scripted delay.");
Check(!compromised.TryStartAttack(6f, false) && compromised.TryStartAttack(6f, true), "Compromised encounter ignored shot feasibility.");
compromised.FinishAttack(7f, 45f);
Check(compromised.ReadyToAttack(7f), "Scripted preparation returned after player fire.");
Check(compromised.TryStartAttack(8f, true), "Reattack remained time gated.");
compromised.CancelUnfiredAttack(9f);
Check(compromised.ReadyToAttack(9f), "Failed aiming restored story protection.");
var armedRetreat = new MuloSmokePolicy();
armedRetreat.ArmEmergency(10f, 2f);
Check(armedRetreat.CanEmergency(12f, false, true) && armedRetreat.EmergencyReady(12f, true, 2f), "Pending retreat smoke expired with the short threat window.");
Check(!armedRetreat.CanEmergency(12f, true, false), "Pending smoke escaped its evasive action.");

var traps = new MuloTrapPolicy();
Check(!traps.CanPlan(0, false, false, false, 30, false), "Trap planned before warning.");
Check(!traps.CanPlan(0, true, true, false, 30, false), "Trap planned under fire.");
Check(!traps.CanPlan(0, true, false, true, 30, false), "Trap displaced a firing opportunity.");
Check(!traps.CanPlan(0, true, false, false, 30, true), "Trap interrupted relocation.");
Check(!traps.CanPlan(0, true, false, false, 19.99f, false) && !traps.CanPlan(0, true, false, false, 60.01f, false), "Trap distance bounds failed.");
Check(traps.CanPlan(0, true, false, false, 20, false) && traps.CanPlan(0, true, false, false, 60, false), "Valid trap opportunity blocked.");
traps.Failed(0);
Check(traps.Planted == 0 && !traps.CanPlan(9.99f, true, false, false, 30, false) && traps.CanPlan(10, true, false, false, 30, false), "Failure advanced trap count or retry was wrong.");
for (var trapIndex = 0; trapIndex < 10; trapIndex++)
{
    var now = 10f + trapIndex * 45f;
    Check(traps.CanPlan(now, true, false, false, 30, false), "Trap cooldown did not expire.");
    traps.Confirmed(now);
    Check(!traps.CanPlan(now + 44.99f, true, false, false, 30, false), "Trap cooldown bypassed.");
}
Check(traps.Planted == 10 && !traps.CanPlan(10000, true, false, false, 30, false), "Ten-trap raid limit bypassed.");
var nativeMines = game.MainModule.GetType("BotMinesData");
Check(nativeMines.Methods.Any(m => m.Name == "CacheAllInRadius" && m.Parameters.Count == 2)
    && nativeMines.Methods.Any(m => m.Name == "StartPlant" && m.Parameters.Count == 1), "Native Partisan contract changed.");
var nativeTripwire = game.MainModule.GetType("EFT.SynchronizableObjects.TripwireSynchronizableObject");
Check(nativeTripwire.Properties.Any(p => p.Name == "PlacerPlayerId") && nativeTripwire.Properties.Any(p => p.Name == "GrenadeItemId"), "Physical trap attribution unavailable.");

var wall = new MuloSmokeWall();
Check(!wall.Active(0), "Smoke wall active before the first successful cloud.");
wall.Begin(10);
Check(wall.Clouds == 1 && wall.Active(10), "First cloud did not arm the continuation.");
Check(!wall.Ready(10.59f, true, 10) && !wall.Ready(11, true, 2.49f)
    && !wall.Ready(11, false, 10), "Smoke clouds can stack without time, movement or displacement.");
Check(wall.Ready(11, true, 2.5f), "Spaced second cloud was blocked.");
wall.Emitted(11);
Check(!wall.Ready(11.5f, true, 10) && wall.Ready(12, true, 2.5f), "Third cloud ignored its own spacing.");
wall.Emitted(12);
Check(wall.Clouds == 3 && wall.Active(12) && wall.Ready(13, true, 2.5f), "Fourth smoke cloud was blocked.");
wall.Emitted(13);
Check(wall.Clouds == 4 && !wall.Active(13) && !wall.Ready(14, true, 100), "Smoke wall emitted more than four clouds.");
wall.Begin(20);
Check(!wall.Active(26), "Blocked smoke wall did not expire.");
wall.Cancel();
Check(!wall.Active(21), "Cancelled retreat retained pending smoke.");
var aidType = game.MainModule.GetType("BotFirstAid");
Check(aidType.Methods.Any(m => m.Name == "ShallStartUse" && m.Parameters.Count == 0)
    && aidType.Methods.Any(m => m.Name == "TryApplyToCurrentPart" && m.Parameters.Count == 2), "Native first-aid contract changed.");
var healAction = client.MainModule.GetType("Senze.Mulo.Client.MuloHealAction");
Check(healAction.BaseType.Name == "CustomLogic", "First aid bypasses the BigBrain action lifecycle.");
Check(healAction.Methods.Single(m => m.Name == "Stop").Body.Instructions.Any(i => i.Operand is MethodReference m
    && m.Name == "CancelCurrent" && m.DeclaringType.Name == "BotAbstractMeds"), "Leaving first aid does not cancel the native treatment.");
Check(MuloMasterkey.CanRegisterForReader(MuloMasterkey.TemplateId, "red-card", "laboratory"), "Masterkey did not match a Labs reader.");
Check(!MuloMasterkey.CanRegisterForReader(MuloMasterkey.TemplateId, "red-card", "shoreline"), "Masterkey unlocked outside Labs.");
Check(!MuloMasterkey.CanRegisterForReader(MuloMasterkey.TemplateId, "red-card", null!), "Masterkey accepted without a raid location.");
Check(!MuloMasterkey.CanRegisterForReader(MuloMasterkey.TemplateId, "", "laboratory"), "Masterkey bypassed a keyless interaction.");
Check(!MuloMasterkey.CanRegisterForReader("normal", "normal", "shoreline")
    && !MuloMasterkey.CanRegisterForReader("wrong", "normal", "laboratory"), "Ordinary key behavior changed.");
Check(!MuloMasterkey.ShouldDrop(0, 0) && MuloMasterkey.ShouldDrop(0, 1)
    && MuloMasterkey.ShouldDrop(0.999, 1) && !MuloMasterkey.ShouldDrop(1, 1), "Rare reward probability boundary failed.");
Check(MuloMasterkey.ShouldDrop(99.999, 100) && !MuloMasterkey.ShouldDrop(-1, 1), "Guaranteed or invalid reward roll failed.");
Check(MuloMasterkey.DropChancePercent == 5 && MuloMasterkey.ShouldDrop(4.999, MuloMasterkey.DropChancePercent)
    && !MuloMasterkey.ShouldDrop(5, MuloMasterkey.DropChancePercent), "Fixed five-percent reward boundary failed.");
Check(!MuloMasterkey.ConsumesEntryUse(MuloMasterkey.TemplateId, "laboratory"), "Masterkey entry still consumes a use.");
Check(MuloMasterkey.ConsumesEntryUse("5c94bbff86f7747ee735c08f", "laboratory"), "Ordinary access card consumption was disabled.");
Check(MuloMasterkey.ConsumesEntryUse(MuloMasterkey.TemplateId, "shoreline")
    && MuloMasterkey.ConsumesEntryUse(MuloMasterkey.TemplateId, null!), "Masterkey entry exemption escaped Labs.");
var verticalObservation = new MuloStationaryObservation(0f, 0f, 0f, 0f, 10f);
verticalObservation.Update(9f, 0f, 3f, 0f);
Check(verticalObservation.StationarySeconds == 9f, "Height tolerance boundary reset the loot point.");
verticalObservation.Update(10f, 0f, 3.01f, 0f);
Check(verticalObservation.StationarySeconds == 0f && !verticalObservation.ApproachRequested, "Floor change retained stationary time.");
verticalObservation.Update(20f, 0f, 3.01f, 0f);
Check(verticalObservation.ApproachRequested, "Stationary observation did not resume on the new level.");
Check(game.MainModule.GetType("EPhraseTrigger").Fields.Single(field => field.Name == "MumblePhrase").Constant.Equals(104), "Native mumble trigger changed.");
var nativeVoice = client.MainModule.GetType("Senze.Mulo.Client.MuloVoice");
var nativeVoiceCalls = nativeVoice.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
    .Select(instruction => instruction.Operand).OfType<MethodReference>().ToList();
Check(nativeVoiceCalls.Any(method => method.DeclaringType.FullName == "EFT.BaseSpeaker" && method.Name == "Play"),
    "Warning does not enter the native speaker/TagBank pipeline.");
Check(!nativeVoiceCalls.Any(method => method.DeclaringType.FullName == "UnityEngine.AudioClip" && method.Name == "Create")
    && !nativeVoiceCalls.Any(method => method.Name == "PlayPhraseClip"), "Procedural voice playback remains active.");
Check(!client.MainModule.Types.Any(type => type.Name.StartsWith("MuloProbe")), "Test layer/action classes remain in the release DLL.");
Check(!nativeVoice.Methods.Any(method => method.Name == "PlayTest"), "Voice-test entry point remains in the release DLL.");
var menuPresentation = client.MainModule.GetType("Senze.Mulo.Client.MuloMenuPresentation");
Check(!menuPresentation.Methods.Any(method => method.Name == "TraceMusic"), "Detailed menu audio trace remains.");
var menuCalls = menuPresentation.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
    .Select(instruction => instruction.Operand).OfType<MethodReference>().ToList();
Check(!menuCalls.Any(method => method.DeclaringType.FullName == "UnityEngine.AudioClip" && method.Name == "GetData"),
    "Menu music is still sampled for audio diagnostics.");
var releasePlugin = client.MainModule.GetType("Senze.Mulo.Client.Plugin");
Check(!releasePlugin.Fields.Any(field => field.FieldType.FullName.Contains("KeyboardShortcut")), "Debug hotkey remains registered.");
var awakeCode = releasePlugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToList();
var supportBind = awakeCode.FindIndex(instruction => instruction.Operand is GenericInstanceMethod method
    && method.Name == "Bind" && method.GenericArguments.Any(argument => argument.FullName == "System.Boolean"));
Check(supportBind >= 2 && awakeCode[supportBind - 2].OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_0,
    "Support logging is not disabled by default.");
Check(awakeCode.Any(instruction => Equals(instruction.Operand, "Support"))
    && awakeCode.Any(instruction => Equals(instruction.Operand, "Enable support logging")), "Support switch is missing.");
Check(releasePlugin.Methods.Single(method => method.Name == "LogVoiceUnavailable").Body.Instructions
    .Any(instruction => instruction.Operand is MethodReference method && method.Name == "LogWarning"),
    "Genuine voice failure warning was removed.");
Console.WriteLine($"Passed {checks} checks: timing, identity, native bindings, combat, medicine and masterkey rules.");

