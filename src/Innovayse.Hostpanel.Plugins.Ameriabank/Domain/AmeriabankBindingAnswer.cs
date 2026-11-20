namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain;

/// <summary>The parts of a <c>MakeBindingPayment</c> answer this plugin acts on.</summary>
/// <param name="PaymentId">The gateway's <c>PaymentID</c>, or <see langword="null"/> when the bank registered no payment.</param>
/// <param name="ResponseCode">The text <c>ResponseCode</c>, or <see langword="null"/> when the answer carried none.</param>
/// <param name="RequiresAuthentication">
/// Whether the bank answered with a 3-D Secure step (<c>AcsUrl</c>), which needs the payer and cannot finish unattended.
/// </param>
internal sealed record AmeriabankBindingAnswer(string? PaymentId, string? ResponseCode, bool RequiresAuthentication);
