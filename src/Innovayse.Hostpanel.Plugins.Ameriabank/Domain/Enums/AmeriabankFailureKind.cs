namespace Innovayse.Hostpanel.Plugins.Ameriabank.Domain.Enums;

/// <summary>Why a call to the vPOS API failed, as reported by the API client.</summary>
internal enum AmeriabankFailureKind
{
    /// <summary>The gateway answered and refused the operation with a response code other than success.</summary>
    Gateway = 1,

    /// <summary>The call failed on this side: no connection, a timeout, a non-JSON body or an unexpected shape.</summary>
    Transport = 2,

    /// <summary>The gateway rejected the merchant credentials (HTTP 401). A configuration mistake, not worth retrying.</summary>
    Unauthorized = 3,
}
