using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace Senze.Mulo.Server;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 100001)]
public sealed class MuloRouter : StaticRouter
{
    public MuloRouter(JsonUtil jsonUtil, MuloSpawns spawns) : base(jsonUtil,
    [
        new RouteAction("/senze/mulo/config", (url, info, sessionId, output, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<object>(spawns.GetClientConfig());
        }, typeof(EmptyRequestData)),
        new RouteAction("/client/match/local/start", (url, info, sessionId, output, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var request = (StartLocalRaidRequestData)info;
            return ValueTask.FromResult<object>(spawns.UpdateRaidResponse(request.Location!, output ?? ""));
        }, typeof(StartLocalRaidRequestData))
    ])
    {
    }
}
