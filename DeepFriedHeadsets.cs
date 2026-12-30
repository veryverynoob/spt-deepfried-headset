// Deep Fried Headsets - port to SPT 4.1.x
// Original author: shwng (MIT License). This is an UNTESTED port based on 4.1 migration notes
// from other mods; the places most likely to need a fix are marked with "VERIFY".
//
// Changes from the 4.0 version:
//   AbstractModMetadata (class, override)  -> IModMetadata (interface, no override; IsBundleMod gone)
//   IOnLoad.OnLoad()                       -> IOnLoad.OnLoadAsync(CancellationToken)
//   DatabaseService.GetItems()             -> injected table (VERIFY the exact table type/property)
//   ISptLogger namespace                   -> SPTarkov.Common.Models.Logging
//   OnLoadOrder.PostDBModLoader            -> removed; TraderRegistration + 1 is used by other 4.1 ports
//   net9.0 -> net10.0, SPTarkov.* packages -> SPTushonka.* (namespaces are still SPTarkov.*)

using SPTarkov.Common.Models.Logging;            // VERIFY: ISptLogger moved here in 4.1
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;       // VERIFY: ModHelper location in 4.1
using SPTarkov.Server.Core.Models.Spt.Mod;       // VERIFY: IModMetadata namespace
using SPTarkov.Server.Core.Models.Spt.Tables;    // TemplateTable (checked in dnSpy: Items is Dictionary<MongoId, TemplateItem>)
using System.Reflection;

namespace DeepFriedHeadsets;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.shwng.deepfriedheadsets";
    public string Name { get; init; } = "Deep Fried Headsets";
    public string Author { get; init; } = "shwng";
    public List<string>? Contributors { get; init; } = ["shwng"];
    public SemanticVersioning.Version Version { get; init; } = new("4.1.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.3");
    public List<string>? Incompatibilities { get; init; } = [];
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public bool HasPrepatcher { get; init; } = false;   // VERIFY: bool vs bool? (IsBundleMod was bool?)
    public string License { get; init; } = "MIT";
}

/// <summary>Config structure (config/config.json). All values are multipliers unless named "Add" or "Set".</summary>
public class HeadsetConfig
{
    // Volume controls
    public double AmbientVolume { get; set; } = 1.5;
    public double HeadphonesMixerVolume { get; set; } = 2.0;
    public double DryVolume { get; set; } = 1.0;
    public double EffectsReturnsGroupVolumeSet { get; set; } = 0;

    // Compressor
    public double CompressorGain { get; set; } = 1.5;
    public double CompressorThreshold { get; set; } = 1.2;
    public double CompressorAttack { get; set; } = 1.0;
    public double CompressorRelease { get; set; } = 1.0;

    // Compressor send levels
    public double AmbientCompressorSendLevel { get; set; } = 1.0;
    public double ClientPlayerCompressorSendLevelSet { get; set; } = 6;
    public double PlayerCompressorSendLevel { get; set; } = 12;
    public double GunsCompressorSendLevelAdd { get; set; } = 12;
    public double EffectsReturnsCompressorSendLevelSet { get; set; } = 0;

    // EQ
    public double EQBandGain { get; set; } = 1.75;
    public double EQBandFrequency { get; set; } = 1.0;
    public double EQBandQ { get; set; } = 1.0;

    // Filters
    public double HighpassFreq { get; set; } = 1.0;
    public double HighpassResonance { get; set; } = 1.0;
    public double LowpassFreq { get; set; } = 1.0;

    // Distortion / spatial
    public double DistortionMultiplier { get; set; } = 0.75;
    public double RolloffMultiplier { get; set; } = 1.00015;
}

[Injectable(TypePriority = OnLoadOrder.TraderRegistration + 1)]   // VERIFY: any slot after items are registered works
public class DeepFriedHeadsetsMod(
    ISptLogger<DeepFriedHeadsetsMod> logger,
    TemplateTable templateTable,
    ModHelper modHelper) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var pathToMod = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        var cfg = modHelper.GetJsonDataFromFile<HeadsetConfig>(pathToMod, "config/config.json");

        var items = templateTable.Items;
        int modifiedCount = 0;

        foreach (var (id, item) in items)
        {
            if (item?.Properties == null) continue;
            var p = item.Properties;

            // Only headsets have all of these
            if (!(p.AmbientVolume.HasValue &&
                  p.HeadphonesMixerVolume.HasValue &&
                  p.CompressorGain.HasValue &&
                  p.CompressorThreshold.HasValue &&
                  p.DryVolume.HasValue))
            {
                continue;
            }

            // Volume
            p.AmbientVolume = ApplyMultiplier(p.AmbientVolume.Value, cfg.AmbientVolume, -50, 50);
            p.HeadphonesMixerVolume = ApplyMultiplier(p.HeadphonesMixerVolume.Value, cfg.HeadphonesMixerVolume, -20, 10);
            p.DryVolume = ApplyMultiplier(p.DryVolume.Value, cfg.DryVolume, -60, 0);

            if (p.EffectsReturnsGroupVolume.HasValue)
                p.EffectsReturnsGroupVolume = cfg.EffectsReturnsGroupVolumeSet;

            // Compressor
            p.CompressorGain = ApplyMultiplier(p.CompressorGain.Value, cfg.CompressorGain, 0, 30);
            p.CompressorThreshold = ApplyMultiplier(p.CompressorThreshold.Value, cfg.CompressorThreshold, -80, -5);

            if (p.CompressorAttack.HasValue)
                p.CompressorAttack = ApplyMultiplier(p.CompressorAttack.Value, cfg.CompressorAttack, 1, 200);
            if (p.CompressorRelease.HasValue)
                p.CompressorRelease = ApplyMultiplier(p.CompressorRelease.Value, cfg.CompressorRelease, 10, 1000);

            // Send levels
            if (p.ClientPlayerCompressorSendLevel.HasValue)
                p.ClientPlayerCompressorSendLevel = cfg.ClientPlayerCompressorSendLevelSet;
            if (p.AmbientCompressorSendLevel.HasValue)
                p.AmbientCompressorSendLevel = p.AmbientCompressorSendLevel.Value * cfg.AmbientCompressorSendLevel;
            if (p.GunsCompressorSendLevel.HasValue)
                p.GunsCompressorSendLevel = p.GunsCompressorSendLevel.Value + cfg.GunsCompressorSendLevelAdd;
            if (p.EffectsReturnsCompressorSendLevel.HasValue)
                p.EffectsReturnsCompressorSendLevel = cfg.EffectsReturnsCompressorSendLevelSet;

            if (p.NpcCompressorSendLevel.HasValue)
                p.NpcCompressorSendLevel = p.NpcCompressorSendLevel.Value == 0
                    ? cfg.PlayerCompressorSendLevel
                    : p.NpcCompressorSendLevel.Value + cfg.PlayerCompressorSendLevel;
            if (p.ObservedPlayerCompressorSendLevel.HasValue)
                p.ObservedPlayerCompressorSendLevel = p.ObservedPlayerCompressorSendLevel.Value == 0
                    ? cfg.PlayerCompressorSendLevel
                    : p.ObservedPlayerCompressorSendLevel.Value + cfg.PlayerCompressorSendLevel;

            // EQ
            if (p.EQBand1Gain.HasValue) p.EQBand1Gain = ApplyMultiplier(p.EQBand1Gain.Value, cfg.EQBandGain, -10, 10);
            if (p.EQBand2Gain.HasValue) p.EQBand2Gain = ApplyMultiplier(p.EQBand2Gain.Value, cfg.EQBandGain, -10, 10);
            if (p.EQBand3Gain.HasValue) p.EQBand3Gain = ApplyMultiplier(p.EQBand3Gain.Value, cfg.EQBandGain, -10, 10);

            if (p.EQBand1Frequency.HasValue) p.EQBand1Frequency = ApplyMultiplier(p.EQBand1Frequency.Value, cfg.EQBandFrequency, 20, 500);
            if (p.EQBand2Frequency.HasValue) p.EQBand2Frequency = ApplyMultiplier(p.EQBand2Frequency.Value, cfg.EQBandFrequency, 200, 5000);
            if (p.EQBand3Frequency.HasValue) p.EQBand3Frequency = ApplyMultiplier(p.EQBand3Frequency.Value, cfg.EQBandFrequency, 2000, 20000);

            if (p.EQBand1Q.HasValue) p.EQBand1Q = ApplyMultiplier(p.EQBand1Q.Value, cfg.EQBandQ, 0.1, 10);
            if (p.EQBand2Q.HasValue) p.EQBand2Q = ApplyMultiplier(p.EQBand2Q.Value, cfg.EQBandQ, 0.1, 10);
            if (p.EQBand3Q.HasValue) p.EQBand3Q = ApplyMultiplier(p.EQBand3Q.Value, cfg.EQBandQ, 0.1, 10);

            // Filters
            if (p.HighpassFreq.HasValue) p.HighpassFreq = ApplyMultiplier(p.HighpassFreq.Value, cfg.HighpassFreq, 20, 2000);
            if (p.HighpassResonance.HasValue) p.HighpassResonance = ApplyMultiplier(p.HighpassResonance.Value, cfg.HighpassResonance, 0.5, 10);
            if (p.LowpassFreq.HasValue) p.LowpassFreq = ApplyMultiplier(p.LowpassFreq.Value, cfg.LowpassFreq, 1000, 22000);

            // Distortion
            if (p.Distortion.HasValue)
                p.Distortion = Math.Min(p.Distortion.Value * cfg.DistortionMultiplier, 1.0);

            // Spatial
            if (p.RolloffMultiplier.HasValue)
                p.RolloffMultiplier = Math.Min(Math.Max(cfg.RolloffMultiplier, p.RolloffMultiplier.Value), 1.35);

            modifiedCount++;
        }

        logger.Info($"Deep Fried Headsets: modified {modifiedCount} headset items");
        return Task.CompletedTask;
    }

    private static double ApplyMultiplier(double val, double multiplier, double clampMin, double clampMax)
        => Math.Clamp(val * multiplier, clampMin, clampMax);
}
