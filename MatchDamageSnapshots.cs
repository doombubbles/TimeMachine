using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using BTD_Mod_Helper;
using Il2CppAssets.Scripts;
using Il2CppAssets.Scripts.Models.Profile;
using Il2CppAssets.Scripts.Simulation;
using Il2CppAssets.Scripts.Unity.Bridge;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppNinjaKiwi.Common.ResourceUtils;
using TowerPopInfo = Il2CppAssets.Scripts.Unity.Bridge.AnalyticsGameSessionInfo.TowerPopInfo;

namespace TimeMachine;

/// <summary>
/// TowerSaveDataModel stores damage for placed towers. Match damage and the end-game tower
/// summaries (which can include sold towers) live in a separate analytics session.
/// </summary>
internal static class MatchDamageSnapshots
{
    private static string Key(int id) => "TimeMachine.MatchDamage.v1." + id.ToString(CultureInfo.InvariantCulture);

    internal static void Save(MapSaveDataModel save, Simulation simulation)
    {
        if (simulation.analyticsTrackerSimManager?.analyticsSimTrackers is not { } trackers) return;

        foreach (var entry in trackers)
        {
            if (entry.Value?.sessionInfo is not { } session) continue;

            try
            {
                var rows = new List<TowerDamageRow>();
                if (session.towersPopInfo is { } popInfo)
                {
                    foreach (var row in popInfo)
                    {
                        rows.Add(new TowerDamageRow(row.towerId.Raw, row.baseId, row.frontierId, row.baseTowerName,
                            row.resultTiers?.ToArray(), row.isHero, row.isParagon, row.heroLevel, row.playerId,
                            row.damageDone, row.cashEarned, row.towerDisplay?.AssetGUID, row.shouldShowCashIconInstead,
                            row.necroBloonsReanimated));
                    }
                }

                var snapshot = new MatchDamage(session.damageDealt, session.bloonsPopped, session.damageDoneToBoss, rows);
                var json = JsonSerializer.Serialize(snapshot);
                save.metaData ??= new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
                save.metaData[Key(entry.Key)] = json;
            }
            catch (Exception e)
            {
                // Optional statistics must not prevent the round itself from being saved.
                ModHelper.Warning<TimeMachineMod>($"Could not save match damage for player {entry.Key}: {e.Message}");
            }
        }
    }

    internal static void Restore(Il2CppSystem.Collections.Generic.Dictionary<string, string>? metadata,
        Simulation simulation)
    {
        if (metadata == null ||
            simulation.analyticsTrackerSimManager?.analyticsSimTrackers is not { } trackers) return;

        foreach (var entry in trackers)
        {
            // Older Time Machine backups do not contain this information; don't guess or zero it.
            if (entry.Value?.sessionInfo is not { } session ||
                !metadata.TryGetValue(Key(entry.Key), out var json)) continue;

            try
            {
                if (JsonSerializer.Deserialize<MatchDamage>(json) is not
                    { Damage: { } damage, Pops: { } pops, BossDamage: { } bossDamage, Rows: { } savedRows })
                    continue;

                var rows = new Il2CppSystem.Collections.Generic.List<TowerPopInfo>();
                foreach (var row in savedRows)
                {
                    rows.Add(new TowerPopInfo
                    {
                        towerId = ObjectId.FromData(row.TowerId),
                        baseId = row.BaseId,
                        frontierId = row.FrontierId,
                        baseTowerName = row.BaseTowerName,
                        resultTiers = row.Tiers == null ? null : new Il2CppStructArray<int>(row.Tiers),
                        isHero = row.Hero,
                        isParagon = row.Paragon,
                        heroLevel = row.HeroLevel,
                        playerId = row.PlayerId,
                        damageDone = row.Damage,
                        cashEarned = row.Cash,
                        towerDisplay = row.DisplayGuid == null ? null : new SpriteReference(row.DisplayGuid),
                        shouldShowCashIconInstead = row.ShowCash,
                        necroBloonsReanimated = row.NecroBloonsReanimated
                    });
                }

                session.towersPopInfo = rows;
                session.damageDealt = damage;
                session.bloonsPopped = pops;
                session.damageDoneToBoss = bossDamage;
            }
            catch (Exception e)
            {
                ModHelper.Warning<TimeMachineMod>($"Could not restore match damage for player {entry.Key}: {e.Message}");
            }
        }
    }

    private sealed record MatchDamage(long? Damage, int? Pops, long? BossDamage, List<TowerDamageRow> Rows);

    private sealed record TowerDamageRow(uint TowerId, string BaseId, int FrontierId, string BaseTowerName,
        int[]? Tiers, bool Hero, bool Paragon, int HeroLevel, int PlayerId, long Damage, long Cash,
        string? DisplayGuid, bool ShowCash, long NecroBloonsReanimated);
}
