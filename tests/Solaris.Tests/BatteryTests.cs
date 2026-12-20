using Solaris.Hardware;

static class BatteryTests
{
    public static void Run(Action<bool, string> check)
    {
        check(Math.Abs(BatteryReading.CalculateWearPercent(50000, 40000)!.Value - 20) < 0.0001, "Desgaste calculado");
        check(BatteryReading.CalculateWearPercent(null, 40000) == null, "Capacidade ausente");
        check(BatteryReading.CalculateWearPercent(0, 40000) == null, "Capacidade inválida");
        check(BatteryReading.CalculateWearPercent(40000, 0) == null, "Carga completa inválida");
        check(BatteryReading.CalculateWearPercent(40000, 45000) == 0, "Capacidade acima do projeto");
        check(BatteryReading.GetStatus(6) == "Carregando", "Estado informado");
        check(BatteryReading.GetStatus(2) == null && BatteryReading.GetStatus(null) == null, "Estado desconhecido");
    }
}
