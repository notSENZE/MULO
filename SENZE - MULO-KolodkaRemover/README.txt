KolodkaRemover 1.0.0
GUID: com.senze.kolodkaremover
Target: SPT 4.1.6 / EFT 0.16.9.5.40743 / Unity 2022.3.43f1

Standalone client plugin shipped alongside SENZE - MULO. This project neither
references nor changes Mulo's client/server projects. No WTT runtime dependency
is needed by this DLL; the cloned item must already exist on the server.

Installation
Copy BepInEx from the release directory into the SPT game directory.
The only plugin file is BepInEx/plugins/SENZE - MULO.Client/KolodkaRemover.dll.
Do not install duplicate copies of this DLL in different plugin folders.
Restart the client after installing or removing the plugin.

Behavior
Only weapon template 6b0f1123c1b7f6513aa00e17 is changed. The plugin matches
these exact renderer GameObject names, including inactive model children:
  ak74m_kolodka_LOD0
  weapon_izhmash_ak74m_kolodka_LOD0

After model assembly finishes, matching renderers receive enabled=false and
forceRenderingOff=true. The second flag prevents native loot visibility from
revealing the part by setting enabled=true again. Each renderer's previous
values are saved and restored before the model returns to the weapon pool.
The game's subsequent pool cleanup retains its own normal behavior.
Reassignment to a non-target weapon also restores any outstanding changes.

Preview, in-hands (local and other players/bots), and body-slot model creation
share the patched factory method in the inspected game build. The plugin edits
only returned model instances. It does not modify the source prefab, meshes,
materials, colliders, weapon data, attachments, or gameplay parameters.
There are no Update/FixedUpdate/LateUpdate callbacks or global object searches.
Only target model initialization traverses that model's renderer hierarchy.

Development logging
BepInEx/config/com.senze.kolodkaremover.cfg:
  [Development]
  DebugLogging = false

Disabled by default for release. Logs use Info level with a [Debug] prefix
so that BepInEx's normal log filter includes them. Entries report the model
instance ID, camera type, animation flag, renderer count, and restoration.
Disable DebugLogging for a release with reduced logging. A missing renderer
on the target weapon produces a warning independently of the debug setting.

Build and checks
Requires the .NET SDK, .NET Framework 4.7.1 reference assemblies, and installed
SPT client assemblies. The SptRoot property defaults to S:/SPT.
  .\Build.ps1 -SptRoot 'S:\SPT' -RunChecks
This builds the plugin and stages release/BepInEx/plugins/SENZE - MULO.Client.
The assembly audit uses Mono.Cecil from the installed BepInEx/core directory.
The lifecycle checks need .NET 10 and compile the actual plugin source against
small managed Unity/BepInEx/Harmony stand-ins. They do not execute the engine
or install Harmony patches. No game DLLs are redistributed with the project.

Validation performed
- Release build against installed SPT 4.1.6: 0 warnings, 0 errors.
- Both exact Harmony targets resolved uniquely in the installed game assembly.
- Preview, hands, and body-slot factory call paths checked in actual IL.
- 120 lifecycle assertions passed, including 100 clone/original reuse cycles,
  both names, exact name matching, original-weapon isolation, restoration of
  initially disabled renderers, synchronous/asynchronous completion, null
  results, exceptions, cancellation, and plugin teardown.

In-game acceptance checklist (not yet executed)
1. Inspect clone and original AK-74M side by side in item inspection, modding,
   and preset previews. Only the clone's Kolodka should be hidden.
2. Equip both weapons in turn; check aiming, reloads, weapon switches, hideout,
   and multiple raids. Original AK-74M and other weapons must remain unchanged.
3. Check another player/bot holding the clone and carrying it on the body.
   Inspect near/far distances and the available third-person views.
4. Drop and pick up both weapons; test loot visibility transitions.
5. Reopen previews repeatedly, alternating clone and original. Use the model
   IDs in debug logs to confirm actual pool reuse and restoration in the game.
6. Confirm no missing-renderer warnings or Harmony errors in LogOutput.log.

Patch notes
1.0.0: Initial standalone plugin. Hide the two verified Kolodka renderers only
on the cloned AK-74M; restore model state on pool return and plugin teardown.

Known issues / limits
In-game visual validation is still required. Managed tests do not establish
Unity rendering behavior, actual pool reuse, or compatibility with other mods.
Only the two supplied LOD0 names are verified; additional Kolodka meshes with
different names are deliberately not guessed. Check distant views in-game.
A different mod explicitly clearing forceRenderingOff after initialization can
override this plugin. No per-frame enforcement is performed.
No live hot-reload support is promised; install/remove with the client closed.

See ANALYSIS.txt for the assembly evidence and patch-point rationale.


Combined Mulo release package
From a checkout containing all three mod folders, build Mulo with
  & '..\SENZE - MULO.Client\Build.ps1'
Then build this plugin and create the combined package with
  .\Build.ps1 -RunChecks
  .\Package-Mulo.ps1 -OutputDirectory '<release folder>'
Package-Mulo.ps1 calls the existing Mulo packager and adds KolodkaRemover.dll
to the Mulo client folder. It does not include README or license files.
Use this combined packager when distributing Mulo with its required helper.
