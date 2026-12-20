using Solaris.Hardware;
using Solaris.Optimizations;

static class SmartProfileTests
{
    public static void Run(Action<bool, string> check)
    {
        check(HardwareIdentity.PciVendor(@"PCI\VEN_10DE&DEV_2507") == HardwareVendor.Nvidia, "identifica NVIDIA por PCI");
        check(HardwareIdentity.PciVendor(@"PCI\VEN_1002&DEV_1234") == HardwareVendor.AMD, "identifica AMD por PCI");
        check(HardwareIdentity.PciVendor(@"PCI\VEN_8086&DEV_1234") == HardwareVendor.Intel, "identifica Intel por PCI");
        check(HardwareIdentity.PciVendor("NVIDIA") == HardwareVendor.Unknown, "nome isolado não identifica fabricante PCI");
        check(HardwareIdentity.DecodeSignature(0x906A3) == (6, 0x9A, 3), "decodifica assinatura Intel");
        check(HardwareIdentity.DecodeSignature(0xA20F12) == (0x19, 0x21, 2), "decodifica assinatura AMD");
        check(HardwareIdentity.CpuGeneration(HardwareVendor.Intel, 6, 0x97) == "Alder Lake", "identifica geração Intel");
        check(HardwareIdentity.CpuGeneration(HardwareVendor.AMD, 0x19, 0x21) == "Zen 3", "identifica geração AMD");
        check(HardwareIdentity.CpuGeneration(HardwareVendor.AMD, 0x19, 0xFF) == null, "geração desconhecida permanece ausente");
        check(HardwareIdentity.GpuSeries(HardwareVendor.Nvidia, "NVIDIA GeForce RTX 3050") == "GeForce RTX série 30", "identifica série RTX");
        check(HardwareIdentity.GpuSeries(HardwareVendor.Nvidia, "NVIDIA GeForce GTX 1660") == "GeForce GTX série 16", "identifica série GTX");
        check(HardwareIdentity.GpuSeries(HardwareVendor.Nvidia, "NVIDIA GeForce GTX 970") == "GeForce GTX série 9", "identifica GTX de três dígitos");
        check(HardwareIdentity.GpuSeries(HardwareVendor.AMD, "AMD Radeon RX 7600") == "RX 7000", "identifica série Radeon");
        check(HardwareIdentity.GpuSeries(HardwareVendor.AMD, "AMD Radeon RX 580") == "RX 500", "identifica Radeon de três dígitos");
        check(HardwareIdentity.GpuSeries(HardwareVendor.Intel, "Intel Arc A770") == "Arc A", "identifica série Arc");
        check(HardwareIdentity.GpuSeries(HardwareVendor.AMD, "NVIDIA GeForce RTX 3050") == null, "rejeita série de fabricante divergente");

        var cpu = new CpuIdentity("CPU", HardwareVendor.Intel, "x64", 6, 12, null, null);
        var intel = new GpuIdentity("Intel", HardwareVendor.Intel, null, null, null, null);
        var nvidia = new GpuIdentity("NVIDIA", HardwareVendor.Nvidia, null, null, null, null);
        var profile = new HardwareProfile(new[] { cpu }, new[] { intel, nvidia },
            new[] { new MemoryModule("RAM", 16UL * 1024 * 1024 * 1024, null) },
            null, null, "Windows 11 Pro", 22631, Array.Empty<string>());
        var gaming = SmartProfileRules.Evaluate(profile, ProfileUse.Gaming);
        check(gaming.Single(f => f.Rule.TweakId == "game-mode").Verdict == ProfileVerdict.Recommended,
            "considera CPU, GPUs, RAM e Windows em conjunto");
        check(!gaming.Single(f => f.Rule.TweakId == "windowed-games").CanApply, "jogo não verificado permanece informativo");
        var unknown = profile with { Cpus = Array.Empty<CpuIdentity>(), Gpus = Array.Empty<GpuIdentity>(),
            Memory = Array.Empty<MemoryModule>(), WindowsBuild = null };
        check(SmartProfileRules.Evaluate(unknown, ProfileUse.Gaming).All(f => !f.CanApply),
            "bloqueia aplicação com hardware e Windows desconhecidos");
        var old = profile with { WindowsBuild = 18363 };
        check(SmartProfileRules.Evaluate(old, ProfileUse.Gaming).Single(f => f.Rule.TweakId == "game-mode").Verdict == ProfileVerdict.Incompatible,
            "rejeita ajuste abaixo do build mínimo");
        var noGpu = profile with { Gpus = Array.Empty<GpuIdentity>() };
        check(!SmartProfileRules.Evaluate(noGpu, ProfileUse.Gaming).Single(f => f.Rule.TweakId == "game-mode").CanApply,
            "não recomenda jogo sem GPU identificada");
        check(SmartProfileRules.Evaluate(profile, ProfileUse.General).Single(f => f.Rule.TweakId == "game-mode").Verdict == ProfileVerdict.Optional,
            "uso geral mantém modo de jogo opcional");
        var discrete = nvidia with { Name = "NVIDIA GeForce RTX 3050", Series = "GeForce RTX série 30" };
        var telemetryProfile = profile with { Gpus = new[] { intel, discrete } };
        var snapshot = new HardwareSnapshot(DateTimeOffset.Now, new[] {
            new SensorReading("gpu", discrete.Name, TelemetryGroup.Gpu, "GPU Memory Total", TelemetryKind.SmallData, 8192, "MB")
        }, null);
        var enriched = HardwareProfileReader.WithTelemetry(telemetryProfile, snapshot);
        check(enriched.Gpus[0].DedicatedMemoryMb == null && enriched.Gpus[1].DedicatedMemoryMb == 8192,
            "associa VRAM somente à GPU correspondente");
    }
}
