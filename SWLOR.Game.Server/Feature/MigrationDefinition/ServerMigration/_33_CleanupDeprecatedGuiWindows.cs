using System;
using System.Numerics;
using System.Threading;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json.Nodes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.MigrationService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;

/// <summary>
/// Removes the deprated fields
/// </summary>
public sealed class _33_CleanupDeprecatedGuiWindows : IServerMigration
{
    public int Version => 33;
    public MigrationExecutionType ExecutionType => MigrationExecutionType.PostCacheLoad;

    public void Migrate()
    {
        var progress = new ServerMigrationProgress(Version, ServerMigrationProgress.CountRecords<Player>());
        var count = progress.BeginSection<Player>();
        if (count > 0)
        {
            foreach(var json in DB.SearchRawJson(new DBQuery<Player>()))
            {
                JToken raw = JObject.Parse(json);
                JObject windows = raw[nameof(Player.WindowGeometries)]?.Value<JObject>();
                windows.Remove("ChangePortrait");
                windows.Remove("DMTools");
                windows.Remove("Outfits");
                windows.Remove("AreaManager");
                windows.Remove("AssociateCharacterSheet");

                // now, can deserialize into object
                var layout = raw.ToObject<Player>();
                if (layout == null)
                {
                    progress.RecordProcessed(false);
                    continue;
                }

                DB.Set(layout);
                progress.RecordProcessed(true);
            }
        }
        progress.FinishSection();
    }
}
