using Microsoft.Extensions.Localization;
using Wasl.Application;
using Wasl.Domain;
using Wasl.UI.Resources;

namespace Wasl.UI.Components;

/// <summary>Cause, en français, de la dernière tentative ratée d'un ticket de la file (US-021).</summary>
public static class ScanFailureText
{
    /// <summary>Null si aucune tentative n'a échoué.</summary>
    public static string? For(IStringLocalizer<Strings> L, PendingScan scan)
    {
        if (!Enum.TryParse<ExtractionStatus>(scan.FailureStatus, out var status))
        {
            return null;
        }

        return status switch
        {
            ExtractionStatus.NotConfigured => L["Trial_Fail_NotConfigured"].Value,
            ExtractionStatus.ImagesNotSupported => L["Trial_Fail_NoImages"].Value,
            ExtractionStatus.PdfNotSupported => L["Trial_Fail_NoPdf"].Value,
            ExtractionStatus.KeyLocked => L["Trial_Fail_Locked"].Value,
            ExtractionStatus.NoKey => L["Trial_Fail_NoKey"].Value,
            ExtractionStatus.InvalidResponse => string.Format(L["Trial_Fail_Invalid"].Value, scan.FailureDetail),
            _ => Transport(L, scan),
        };
    }

    private static string Transport(IStringLocalizer<Strings> L, PendingScan scan)
    {
        var code = scan.FailureHttpStatus?.ToString() ?? string.Empty;
        return Enum.TryParse<AiTestOutcome>(scan.FailureTransport, out var outcome)
            ? outcome switch
            {
                AiTestOutcome.KeyRejected => string.Format(L["Ai_Result_KeyRejected"].Value, code),
                AiTestOutcome.QuotaOrRateLimit => string.Format(L["Ai_Result_QuotaOrRateLimit"].Value, code),
                AiTestOutcome.NotFound => string.Format(L["Ai_Result_NotFound"].Value, code),
                AiTestOutcome.BadRequest => string.Format(L["Ai_Result_BadRequest"].Value, code),
                AiTestOutcome.ServerError => string.Format(L["Ai_Result_ServerError"].Value, code),
                AiTestOutcome.Blocked => L["Ai_Result_Blocked"].Value,
                AiTestOutcome.Timeout => L["Ai_Result_Timeout"].Value,
                _ => string.Format(L["Ai_Result_Unexpected"].Value, code),
            }
            : string.Format(L["Ai_Result_Unexpected"].Value, code);
    }
}
