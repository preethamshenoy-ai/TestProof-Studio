using System.Globalization;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.Core.Models;

public enum TestStatus
{
    NotRun = 0,
    Pass = 1,
    Fail = 2,
    Blocked = 3
}

public static class TestStatusExtensions
{
    public static string ToDisplayString(this TestStatus status, CultureInfo? culture = null) => status switch
    {
        TestStatus.Pass => Strings.Get("StatusPass", culture),
        TestStatus.Fail => Strings.Get("StatusFail", culture),
        TestStatus.Blocked => Strings.Get("StatusBlocked", culture),
        _ => Strings.Get("StatusNotRun", culture)
    };

    public static string ToInvariantString(this TestStatus status) => status switch
    {
        TestStatus.Pass => "Pass",
        TestStatus.Fail => "Fail",
        TestStatus.Blocked => "Blocked",
        _ => "NotRun"
    };

    public static TestStatus ParseStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return TestStatus.NotRun;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "pass" or "passed" or "ok" or "success"
                or "bestanden" or "erfolgreich"
                or "réussi" or "reussi" or "succès" or "succes" or "validé" or "valide"
                or "aprobado" or "éxito" or "exito" or "correcto"
                or "合格" => TestStatus.Pass,

            "fail" or "failed" or "error" or "defect" or "nok"
                or "fehlgeschlagen" or "fehler" or "nicht bestanden"
                or "échoué" or "echoue" or "échec" or "echec"
                or "fallido" or "fallo" or "reprobado"
                or "不合格" or "失敗" => TestStatus.Fail,

            "block" or "blocked" or "on hold"
                or "blockiert" or "gesperrt"
                or "bloqué" or "bloque"
                or "bloqueado"
                or "ブロック" or "保留" => TestStatus.Blocked,

            _ => TestStatus.NotRun
        };
    }
}
