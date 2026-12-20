using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Solaris.Optimizations;

public sealed class Record
{
    public string File { get; set; } = "";
    public string TweakId { get; set; } = "";
    public string Category { get; set; } = "Otimização";
    public string Name { get; set; } = "";
    public DateTime When { get; set; }
    public State Before { get; set; } = new();
    public State After { get; set; } = new();
    /// true enquanto existe um backup que ainda pode ser restaurado.
    public bool Revertible { get; set; }
    public bool RequiresReboot { get; set; }
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public string? Details { get; set; }
}

public enum Status
{
    NotChecked,
    Recommended,
    Available,
    Applied,
    RevertAvailable,
    RebootRequired,
    Attention,
    Error,
    Unsupported
}

public sealed record CheckResult(Status Status, string Detail);
public sealed record OpResult(bool Success, string Message);

/// VERIFICAR -> BACKUP -> APLICAR -> VALIDAR -> REVERTER. Um arquivo de registro por operação.
public sealed class Engine
{
    readonly string _dir;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public Engine(string historyDir)
    {
        _dir = historyDir;
        Directory.CreateDirectory(_dir);
    }

    static DateTime LastBootLocal() => DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);

    public List<Record> History()
    {
        Directory.CreateDirectory(_dir);
        var list = new List<Record>();
        foreach (var f in Directory.GetFiles(_dir, "*.json"))
        {
            try
            {
                var r = JsonSerializer.Deserialize<Record>(System.IO.File.ReadAllText(f), Json);
                if (r == null) continue;
                r.File = f;
                list.Add(r);
            }
            catch (Exception ex)
            {
                list.Add(new Record { File = f, Name = Path.GetFileName(f), Message = "Registro ilegível: " + ex.Message });
            }
        }
        return list.OrderByDescending(r => r.When).ToList();
    }

    public Record? Active(string tweakId) => History().FirstOrDefault(r => r.Revertible && r.TweakId == tweakId);

    void Save(Record r)
    {
        Directory.CreateDirectory(_dir);
        if (r.File == "") r.File = Path.Combine(_dir, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.json");
        var tmp = r.File + ".tmp";
        System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(r, Json));
        System.IO.File.Move(tmp, r.File, overwrite: true);
    }

    public CheckResult Check(Tweak t)
    {
        if (!t.Supported) return new(Status.Unsupported, "Não disponível nesta versão do Windows.");
        try
        {
            var now = t.Read();
            var active = Active(t.Id);
            if (active != null)
            {
                if (now.SameAs(active.After) || now.SameAs(t.Target))
                {
                    if ((t.RequiresReboot || active.RequiresReboot) && active.When >= LastBootLocal())
                        return new(Status.RebootRequired, $"Aplicado pelo SOLARIS em {active.When:dd/MM HH:mm}. Reinicie o PC para concluir. " + now.Describe());
                    return new(Status.RevertAvailable, $"Aplicado pelo SOLARIS em {active.When:dd/MM HH:mm}. " + now.Describe());
                }
                return new(Status.Attention, "O SOLARIS aplicou isto, mas o valor atual é diferente. " + now.Describe());
            }
            if (now.SameAs(t.Target)) return new(Status.Applied, now.Describe());
            return new(t.Safe && !t.IsSecurityOption ? Status.Recommended : Status.Available, now.Describe());
        }
        catch (Exception ex) { return new(Status.Error, ex.Message); }
    }

    public async Task<OpResult> ApplyAsync(Tweak t, Action<int>? step = null)
    {
        if (!t.Supported) return new(false, "Não disponível nesta versão do Windows.");
        step?.Invoke(0);
        State before;
        try { before = t.Read(); }
        catch (Exception ex) { return new(false, "Falha ao verificar: " + ex.Message); }

        if (before.SameAs(t.Target)) return new(true, "Já estava aplicado. Nada foi alterado.");
        if (Active(t.Id) != null)
            return new(false, "Já existe um backup desta otimização e o valor mudou desde então. Use Reverter antes de aplicar de novo.");

        step?.Invoke(1);
        var rec = new Record
        {
            TweakId = t.Id,
            Category = t.IsSecurityOption ? "Segurança do Windows" : t.Category,
            Name = t.Name,
            When = DateTime.Now,
            Before = before,
            After = t.Target,
            Revertible = true,
            RequiresReboot = t.RequiresReboot,
            Message = "Iniciado",
        };
        try { Save(rec); }
        catch (Exception ex) { return new(false, "Não foi possível gravar o backup, então nada foi alterado: " + ex.Message); }

        step?.Invoke(2);
        string? error = null;
        try { await t.WriteAsync(t.Target); }
        catch (Exception ex) { error = ex.Message; }

        step?.Invoke(3);
        State? after = null;
        try { after = t.Read(); }
        catch (Exception ex) { error ??= "Não foi possível validar: " + ex.Message; }

        if (error == null && after != null && after.SameAs(t.Target))
        {
            rec.Success = true;
            rec.Message = t.RequiresReboot
                ? "Aplicado e validado. Reinicie o computador para concluir."
                : "Aplicado e validado.";
            return Finish(rec, new(true, rec.Message));
        }

        error ??= "O Windows não manteve o valor aplicado.";
        if (after != null && after.SameAs(before))
        {
            rec.Revertible = false;
            rec.Message = error;
            return Finish(rec, new(false, error));
        }

        try
        {
            await t.WriteAsync(before);
            if (t.Read().SameAs(before))
            {
                rec.Revertible = false;
                rec.Message = error + " O estado anterior foi restaurado.";
                return Finish(rec, new(false, rec.Message));
            }
        }
        catch { }
        rec.Message = error + " O estado pode ter ficado parcial. O backup foi mantido: use Reverter.";
        return Finish(rec, new(false, rec.Message));
    }

    /// null = pode reverter direto; texto = pedir confirmação antes.
    public string? RevertWarning(Tweak t)
    {
        var rec = Active(t.Id);
        if (rec == null) return null;
        var now = t.Read();
        if (now.SameAs(rec.After) || now.SameAs(rec.Before)) return null;
        return $"Este ajuste foi modificado fora do SOLARIS depois de aplicado.\n\nAgora: {now.Describe()}\nSerá restaurado para: {rec.Before.Describe()}";
    }

    public async Task<OpResult> RevertAsync(Tweak t)
    {
        var rec = Active(t.Id);
        if (rec == null) return new(false, "Não há backup do SOLARIS para esta otimização.");
        try
        {
            if (!t.Read().SameAs(rec.Before)) await t.WriteAsync(rec.Before);
            if (!t.Read().SameAs(rec.Before)) return new(false, "A reversão foi enviada, mas o valor não voltou. O backup foi mantido.");
        }
        catch (Exception ex) { return new(false, "Não foi possível reverter: " + ex.Message + " O backup foi mantido."); }

        rec.Revertible = false;
        rec.Message = t.RequiresReboot
            ? $"Revertido e validado em {DateTime.Now:dd/MM/yyyy HH:mm}. Reinicie para concluir."
            : $"Revertido e validado em {DateTime.Now:dd/MM/yyyy HH:mm}.";
        return Finish(rec, new(true, t.RequiresReboot
            ? "Estado anterior restaurado e validado. Reinicie o computador para concluir."
            : "Estado anterior restaurado e validado."));
    }

    OpResult Finish(Record rec, OpResult result)
    {
        try { Save(rec); return result; }
        catch (Exception ex) { return new(result.Success, result.Message + " (Aviso: o histórico não pôde ser atualizado: " + ex.Message + ")"); }
    }

    public void Log(string name, OpResult result, string category = "Operação", string? details = null) =>
        Save(new Record
        {
            Category = category,
            Name = name,
            When = DateTime.Now,
            Success = result.Success,
            Message = result.Message,
            Details = details,
        });
}
