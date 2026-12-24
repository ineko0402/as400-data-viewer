using System.Text.Json;

internal sealed record LedgerAging(int Yellow = 5, int Orange = 8)
{
    public int Level(DateOnly? shipment, DateOnly today) =>
        shipment is not { } date ? 0 : date <= today.AddMonths(-Orange) ? 2 :
        date <= today.AddMonths(-Yellow) ? 1 : 0;
}

internal sealed record PaymentRule(string Code, int Days, int Months, int Day, string Notes)
{
    public DateOnly Calculate(DateOnly shipment)
    {
        var shifted = shipment.AddDays(Days).AddMonths(Months);
        return Day == 0 ? LedgerMonthlyReport.Cutoff(shifted) :
            new DateOnly(shifted.Year, shifted.Month, 1).AddDays(Day - 1);
    }
}

internal sealed record LedgerPreferences(LedgerAging Aging, PaymentRule[] Rules)
{
    public static LedgerPreferences Defaults => new(new(), [
        new("BC", 0, 3, 26, "月末締め翌々月26日ごろ入金"),
        new("Gﾀ", 0, 2, 0, "月末締め翌月末入金"),
        new("TU", 5, 2, 0, "検収日基準"),
        new("Kｼ", 10, 2, 0, "20日前後締め翌々月末入金"),
        new("BE", 75, 0, 0, "75日前後"),
        new("Tﾜ", 10, 1, 20, "20日前後締め翌月20日ごろ入金")
    ]);
}

internal sealed partial class Viewer
{
    private static string LedgerPreferencesPath => Path.Combine(LedgerDirectory, "ledger-preferences.json");

    private static LedgerPreferences ReadLedgerPreferences() => File.Exists(LedgerPreferencesPath)
        ? JsonSerializer.Deserialize<LedgerPreferences>(File.ReadAllText(LedgerPreferencesPath))
            ?? throw new IOException("台帳設定を読み込めませんでした。")
        : LedgerPreferences.Defaults;

    private void UpdateLedgerPreferences(JsonElement request, bool aging)
    {
        using (LockLedger())
        {
            var preferences = ReadLedgerPreferences();
            if (aging)
            {
                var value = request.GetProperty("aging").Deserialize<LedgerAging>()!;
                if (value.Yellow < 1 || value.Orange <= value.Yellow || value.Orange > 120)
                    throw new ArgumentException("月数は1〜120の範囲で、オレンジを黄色より大きくしてください。");
                preferences = preferences with { Aging = value };
            }
            else
            {
                var rules = request.GetProperty("rules").Deserialize<PaymentRule[]>()!
                    .Select(rule => rule with { Code = rule.Code.Trim(), Notes = rule.Notes.Trim() }).ToArray();
                if (rules.Any(rule => NormalizePaymentCode(rule.Code).Length != 2 || rule.Days is < -366 or > 366 ||
                    rule.Months is < -120 or > 120 || rule.Day is < 0 or > 31) ||
                    rules.Select(rule => NormalizePaymentCode(rule.Code)).Distinct().Count() != rules.Length)
                    throw new ArgumentException("得意先コードの重複と、日数・月シフト・日シフトの入力範囲を確認してください。");
                preferences = preferences with { Rules = rules };
            }

            WritePortableFile(LedgerPreferencesPath, JsonSerializer.SerializeToUtf8Bytes(preferences));
        }

        if (aging) LoadLedger();
        else ShowPaymentForecast();
    }

    private static string NormalizePaymentCode(string code) =>
        code.Trim().Normalize(System.Text.NormalizationForm.FormKC).ToUpperInvariant();
}
