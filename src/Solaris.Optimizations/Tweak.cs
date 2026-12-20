using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Solaris.Optimizations;

public enum RiskLevel
{
    Low,
    Medium,
    High
}

/// Estado de uma otimização: chave -> valor. null significa "o valor não existe".
public sealed class State : Dictionary<string, string?>
{
    public State() { }
    public State(IDictionary<string, string?> other) : base(other) { }

    public bool SameAs(IDictionary<string, string?> other) =>
        Count == other.Count && this.All(p => other.TryGetValue(p.Key, out var v) && v == p.Value);

    public string Describe() =>
        string.Join("; ", this.Select(p => $"{p.Key} = {p.Value ?? "(não definido)"}"));
}

public abstract class Tweak
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Benefit { get; init; }
    public required string Changes { get; init; }
    public string? Risk { get; init; }
    public RiskLevel RiskLevel { get; init; } = RiskLevel.Low;
    /// Entra no botão "Otimizar meu PC" / Smart Scan automático como Recomendado.
    public bool Safe { get; init; }
    public virtual bool NeedsAdmin => false;
    public virtual bool RequiresReboot => false;
    /// Opções da seção 8 (Segurança do Windows): nunca entram no Smart Scan ou Gaming Mode.
    public bool IsSecurityOption { get; init; }
    public int MinBuild { get; init; }

    public bool Supported => Environment.OSVersion.Version.Build >= MinBuild;

    /// Lê o estado real. Lança exceção se não for possível ler.
    public abstract State Read();
    public abstract State Target { get; }
    /// Escreve o estado pedido (usado tanto para aplicar quanto para reverter).
    public abstract Task WriteAsync(State state);
}
