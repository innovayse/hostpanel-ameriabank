# Hostpanel Ameriabank plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Ameriabank on the plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/ameriabank) |
[Discord](https://discord.gg/NfqTkyTgD)

**Where to get it.** This plugin has its own page on the [plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/ameriabank). **Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel documentation.

Card payments through the Ameriabank vPOS 3.x hosted payment page, as an external payment plugin for
[Hostpanel](https://github.com/innovayse/hostpanel), published by Innovayse. It is built only against the plugin SDK
([`Hostpanel.Sdk` 3.19.0 on nuget.org](https://www.nuget.org/packages/Hostpanel.Sdk)), never against the host.
The manifest's `sdkVersion` of `1.0` is the plugin contract level the host checks, not the version of the SDK package:
the package is at 3.19.0 (the manifest's `sdkPackageVersion`) while the contract level it implements is still 1.0.
The plugin needs Hostpanel **0.12.0** or later (`minHostVersion`), the first host release that ships `Hostpanel.Sdk` 3.19.0.

The plugin registers a payment, sends the payer to the bank's page, and decides whether the invoice is paid
by asking the bank (`GetPaymentDetails`), not by trusting the parameters of the return address. It can also
refund a payment, reverse one that is not settled yet, and save the payer's card for later charges without the payer.

## Install

1. Download `hostpanel-ameriabank-<version>.zip` from the plugin page on the
   [plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/ameriabank). Check it against the `.sha256` file beside it.
2. The package is signed. Add the public key of the release key to your deployment's
   `PluginSigning:OperatorKeys` (`PluginSigning__OperatorKeys__0__KeyId` and `__PublicKey`), or the host
   refuses it with `PLUGIN_SIGNATURE_KEY_UNKNOWN`.
3. Upload the zip in **Settings, Plugin Manager, Install Plugin** and restart from the banner.
4. Open **Integrations**, find **Ameriabank vPOS**, fill in the settings below, save and enable.

## Settings

| Key | Label | Kind | Required | Meaning |
|---|---|---|---|---|
| `clientId` | Client ID | text | yes | The merchant `ClientID` the bank issued. |
| `username` | API username | text | yes | The vPOS API user. |
| `password` | API password | secret | yes | The vPOS API password. Stored encrypted, never shown again. |
| `testMode` | Test mode | boolean | no, default on | On sends requests to the bank's test environment, off to the live one. An unset switch means test. |
| `currency` | Currency | select | no, default `051` | `051` AMD, `840` USD, `978` EUR, `643` RUB. |

| Environment | Base address |
|---|---|
| Test | `https://servicestest.ameriabank.am/VPOS` |
| Live | `https://services.ameriabank.am/VPOS` |

## How it maps to the vPOS API

| Host contract (`IPaymentPlugin`) | vPOS operation | Notes |
|---|---|---|
| `CreatePaymentAsync` | `POST api/VPOS/InitPayment` | One-stage payment (`PaymentServiceType` 1). `ResponseCode` 1 is success. Returns `PaymentID` as the gateway order id and `{base}/Payments/Pay?id={PaymentID}&lang={am\|ru\|en}` as the redirect. |
| `GetStatusAsync` | `POST api/VPOS/GetPaymentDetails` | Paid only when `OrderStatus` is 2 (deposited) and `ResponseCode` is `00`. The amount and currency are reported so the host can refuse a mismatch. A deposited payment with no positive deposited or approved amount that is exact to the minor unit, or no currency the plugin charges in, stays pending with a warning. |
| `RefundAsync(RefundInstruction)` | `POST api/VPOS/RefundPayment` | Major-unit `Amount`, full or partial. `ResponseCode` `00` is success. The bank has no idempotency key, so the host's `RefundId` is not sent. `GetPaymentDetails` is read first and the refund is skipped, answering the payment id, when its `RefundedAmount` is at least `AlreadyRefundedMinor + AmountMinor` of the instruction; otherwise it is sent, so a smaller second partial refund goes through and only a retry is skipped. If the answer carries no `RefundedAmount` the plugin counts nothing as refunded and the bank refusing a refund beyond the refundable amount is the only protection. A `RefundedAmount` that is present but not an exact amount (more than two decimals, or too large) throws and nothing is refunded. A status that cannot be read throws and nothing is refunded. |
| `CancelPaymentAsync` (`IPaymentCancelPlugin`) | `POST api/VPOS/CancelPayment` | Reverses a payment that is not settled: `Cancelled`. A refusal is followed by one `GetPaymentDetails`: reversed is `AlreadyCancelled`, deposited, refunded or declined is `NotCancellable`, anything else rethrows the refusal. |

### Saved cards (`IStoredCredentialPlugin`, capability `storedCredentials`)

The bank binds a card under a merchant chosen `CardHolderID`. The plugin uses the host's client reference as that id, so
creating a customer needs no call, and the customer reference and the method reference are the same value (one binding per
card holder).

| Host contract | vPOS operation | Notes |
|---|---|---|
| `CreatePaymentAsync` with `SavePaymentMethod` | `InitPayment` with `CardHolderID` | The bank binds the card on that payment. A save request with no usable customer reference is refused before the bank is called. |
| `GetStatusAsync` | `GetPaymentDetails` | A paid payment whose answer carries `CardHolderID` and `BindingID` reports `SavedMethod`: the card holder id as the reference, the last four digits of `CardNumber` and the expiry from `ExpDate`. |
| `BeginSaveMethodAsync` | none | Refused (`NotSupportedException`): the bank binds a card only within a payment. `CompleteSaveMethodAsync` answers "not saved". |
| `ListMethodsAsync` | `GetBindings` | The active binding of the card holder. |
| `SetDefaultMethodAsync` | `GetBindings` | One binding per card holder, so it only confirms the binding is active. |
| `RemoveMethodAsync` | `DeactivateBinding` | |
| `ChargeAsync` | `GetPaymentId`, `MakeBindingPayment`, `GetPaymentDetails` | The bank `OrderID` is derived from the idempotency key (SHA-256, 18 digits), so it is the record of the charge: the order is looked up first and a key that already charged answers that charge. The charge is then read with the same mapping as a hosted payment, so only a deposited payment with `00` succeeds. A refusal that registers no payment is declined. An answer with a 3-D Secure step (`AcsUrl`) answers the action required outcome with the bank's hosted payment page for the registered payment, and the host resolves the settled outcome through `FindChargeAsync`. An approval that names no payment throws, because the outcome is unknown. |
| `FindChargeAsync` | `GetPaymentId`, `GetPaymentDetails` | Not found only when the bank answers that it does not know the key's order (assumption 14). Any other answer without a payment throws, so a refused lookup never reads as a charge that did not happen. |

Status mapping: `OrderStatus` 2 with `00` is paid; 3 (reversed), 4 (refunded) and 6 (declined) are declined;
0, 1, 5 and anything unknown are pending. A "deposited" answer without `00` is treated as pending, never
as paid. An answer with no status and an error code throws, so a reconciler retries instead of reading it as unpaid.

Errors surface as `AmeriabankApiException` with a kind (`Gateway`, `Transport`, `Unauthorized`) and the
gateway code. Only the response code is logged or returned: the bank's own message text is neither, and credentials
are never logged or put in a message.

Two checks run before or around a call that carries credentials. The return address the host passes must be an absolute
`https` address with no credentials in it, or `CreatePaymentAsync` refuses it before the bank is called. A redirect
answer (HTTP 3xx), or an answer that came from another address than the one posted to, is refused as a transport
failure: the host owns the HTTP handler, so this code cannot switch redirects off, and it never follows one itself.
A paid status reports the deposited amount, else the approved one. A deposited payment with neither, with an amount finer than a luma
(never rounded) or with no currency the plugin charges in stays pending with a warning; the registered amount is never reported as the
captured one.

## Assumptions to verify in the sandbox

The bank publishes the vPOS 3.x operation list and field names on its test environment's help page
(`https://servicestest.ameriabank.am/VPOS/help`); the integration guide behind the merchant agreement
carries the rest. The items below are not stated on the public page and were written from the guide as
recalled. They are the first things to confirm with sandbox credentials, and each lives in one place.

1. **`OrderID` is a number.** The host's order number is text in one fixed format,
   `INV<invoiceId>-<ten digit Unix second>` (`INV7-1755850000`). `AmeriabankOrderIds` joins the invoice id and the ten
   digits (`71755850000`) and sends that. Because the invoice id has no leading zero and the second is always ten
   digits, two different order numbers can never give one id; any text outside that format is refused instead of
   guessed at. If the bank's `OrderID` is 32-bit, this fails at `InitPayment` and the mapping in that one class changes.
2. **`Amount` is in major units** with the decimals of the currency, two for every currency this plugin offers (`1200.00`), converted from the host's minor units by `PluginMoney` of the SDK.
3. **`Currency` is the ISO 4217 numeric code** (`051`). The details answer may write letters; both are accepted.
4. **Status numbering** of `OrderStatus` (0 to 6) follows the card processing numbering the bank's guide
   uses. Only 2 counts as paid.
5. **Success codes**: integer 1 for `InitPayment`, text `00` for the other operations.
6. **The payment page** is `{base}/Payments/Pay?id={PaymentID}&lang={am|ru|en}`, Armenian being `am`.
7. **The return address** receives `orderID`, `paymentID`, `resposneCode` (the bank's spelling) and `opaque`
   as query parameters. They are not read: the host confirms with `GetPaymentDetails`.
8. **`Opaque`** carries the host's order number for diagnostics; the **description** is cut to 99 UTF-16 code units,
   never through a surrogate pair (the guide's limit is not stated, this is the conservative value).
9. **Cancel versus refund**: `CancelPayment` works only before the bank day closes; after that the bank
   wants `RefundPayment`. The plugin does not pick between them for the host.
10. **HTTP 401** means rejected credentials. The bank is expected to answer 200 with a response code for
    business errors; a non-JSON answer of any status is a transport failure.
11. **The `GetPaymentDetails` answer has no `PaymentID`.** The bank's help page for the operation (`https://servicestest.ameriabank.am/VPOS/help/Api/POST-api-VPOS-GetPaymentDetails`) lists the id in the request only, so the answer is the bank's reply to the id that was posted and no id is compared. Confirm with a sandbox answer.
12. **Two-stage payments** (`ConfirmPayment`) need a capture contract in the SDK (`Hostpanel.Sdk` 3.19.0 has none) and are out of scope.
12a. **`Timeout`** of `InitPayment` is an integer the public help page lists without a unit. It is sent as seconds, at most 1200 and only
    when the invoice has at least 60 seconds left (`PaymentInstruction.DueAt`); otherwise it is left out and the bank's default applies.
    Confirm the unit with sandbox credentials. It lives in one place, `AmeriabankTimeouts`.
13. **Card bindings** (read from the bank's help page, never run against the sandbox): `CardHolderID` accepts the host's client
    reference (ASCII letters, digits, hyphen, underscore, at most 64); `PaymentType` 6 (`BindingMainRest`) is what the binding
    operations expect; `GetBindings` and `DeactivateBinding` answer the text code `00` on success; `GetBindings` returns
    one active binding per card holder; `CardPan` ends in the last four digits; `ExpDate` is `MMYY` or `YYYYMM`; an unknown
    order answers `GetPaymentId` with no `PaymentId` (see assumption 14); and the bank accepts an `OrderID` of up to 18 digits. Each is in one
    place: `AmeriabankCardHolders`, `AmeriabankPaymentType`, `AmeriabankCards`, `AmeriabankOrderIds.FromIdempotencyKey`.
14. **Unknown order code**: `GetPaymentId` answers the response code `12` with no `PaymentId` for an order the bank has never
    seen. The code is not on the public help page. Any other code without a payment is treated as a refusal of the question
    and thrown. It lives in one place, `AmeriabankResponseCodes.OrderNotFound`.
15. **3-D Secure on a stored charge**: the hosted payment page of the registered payment (not the `AcsUrl`, which belongs to
    the issuer) finishes the payer's authentication, and the order status then settles as for a hosted payment.

The host registers no named HTTP client for this plugin, so the factory returns a default one. The plugin caps
its timeout at 30 seconds; retry and circuit breaking would have to come from the host. It cannot turn redirects off on
that client, which is why it refuses a redirected answer (see above).

## Develop

```bash
dotnet restore Innovayse.Hostpanel.Plugins.Ameriabank.sln
dotnet build Innovayse.Hostpanel.Plugins.Ameriabank.sln -c Release
dotnet test Innovayse.Hostpanel.Plugins.Ameriabank.sln -c Release
```

The tests use a fake HTTP handler (`tests/Innovayse.Hostpanel.Plugins.Ameriabank.Tests/Fixtures/FakeHttpMessageHandler.cs`) and
never reach the bank. `PluginManifestTests` pins `plugin.json` to the code: settings keys, entry point, version and SDK major,
and `Architecture/LayerDependencyTests` pins the layer rules.

The build enforces `rules/documentation.md`: it fails on a missing summary of any member, private ones included
(`SA1600` from `StyleCop.Analyzers`, configured in `stylecop.json`, every other StyleCop rule off), and on a missing brace.

### Layout

```
src/Innovayse.Hostpanel.Plugins.Ameriabank/
  Domain/            amounts, currencies, languages, order ids, card holders, cards, payment page address, operation names, response codes, init and binding requests, payment details, enums
  Application/       AmeriabankPaymentGateway (the entry point), AmeriabankStatusMapper, AmeriabankStoredCredentialService, Interfaces/IAmeriabankApi (the port)
  Infrastructure/    AmeriabankApiClient, endpoints, Json/, Configuration/, Exceptions/
  plugin.json        the manifest shipped in the package
  assets/icon.svg    the plugin icon named by "icon" in plugin.json (the official Ameriabank mark from ameriabank.am)
screenshots/ameriabank-cover.webp   the cover image the marketplace shows (WebP, at most 2 MiB), shipped in the package
design/ameriabank-cover.svg         the editable source of the cover image (not packaged)
tests/Innovayse.Hostpanel.Plugins.Ameriabank.Tests/   mirrors src/, plus Architecture/ and Fixtures/
rules/                                                the house rules for this repository (start with rules/README.md)
.github/workflows/                                    ci.yml, release.yml
```

See `CONTRIBUTING.md` and `rules/`.

## Signing and release

The package is signed with an Ed25519 key that belongs to Innovayse. The private key exists only as a secret of the
protected `release` environment of this repository; it is never in the repository, in a log or on a branch workflow.

1. Raise `<Version>` in `src/Innovayse.Hostpanel.Plugins.Ameriabank/Innovayse.Hostpanel.Plugins.Ameriabank.csproj` and `version` in
   `plugin.json` to the same number, and add a `CHANGELOG.md` section headed `## [X.Y.Z]` with at least 10 characters of notes: the file ships inside the package, the marketplace shows that section as the release notes, and the release stops without it.
2. Merge to `main` once `ci.yml` (build with warnings as errors, tests, package check) is green.
3. Create the tag `vX.Y.Z` on the merged commit and push the tag. `release.yml` checks that the tagged commit is an
   ancestor of `origin/main`, that the tag, the project version and the manifest version agree, builds and tests, then waits for a reviewer to approve the `release` environment.
4. After approval it stages exactly `Innovayse.Hostpanel.Plugins.Ameriabank.dll`, `plugin.json`, `CHANGELOG.md`, `assets/icon.svg` and the `screenshots/` images (no SDK or host assembly), signs the folder with the Hostpanel
   `PluginSigner`, zips it as `hostpanel-ameriabank-X.Y.Z.zip` and publishes a GitHub release with the zip and its SHA-256.
5. The `publish` job uploads that signed zip, downloaded from the release, to the plugin marketplace.

One-time setup by the repository owner:

1. Generate a key outside any git working tree and keep it offline: in a Hostpanel checkout run
   `dotnet run --project backend/tools/Innovayse.Hostpanel.PluginSigner -- keygen ameriabank.key`. Publish the printed public key
   and choose a key id.
2. Create the environment `release` (Settings, Environments) with required reviewers and deployment tags limited to `v*`.
   Add the environment secrets `PLUGIN_SIGNING_KEY` (the content of the key file) and `PLUGIN_SIGNING_KEY_ID`.
3. Add the repository variable `HOSTPANEL_SIGNER_REF`: the full commit SHA of the public Hostpanel repository the signer is
   built from. A commit, never a branch, so the tool that touches the key cannot change under a release.

**Marketplace.** After the GitHub release the `publish` job uploads the signed zip, downloaded from that release, to the plugin
marketplace (`POST /v1/plugins/ameriabank/versions`). Required configuration, by name only:

| Name | Kind | Where | Meaning |
|---|---|---|---|
| `HOSTPANEL_PLUGINS_API_KEY` | secret | `release` environment | Upload-only organization API key (prefix `hpk_`) of the official publisher. |
| `HOSTPANEL_PLUGINS_API_URL` | variable | organization or repository | The https origin of the marketplace API: an `innovayse.com` subdomain (`https://<name>.innovayse.com`), without a path, port or user info. |

The `release` job refuses to start when either is missing or the URL is not an `innovayse.com` https origin, before anything
is signed or released, so publishing is never skipped silently. The key is read from the environment only and is never
printed. A re-run is safe: when the GitHub release for the tag already exists, the `plan` job skips building, signing and
creating it, and the `publish` job uploads the signed zip downloaded from that release, so the marketplace always gets the
same bytes. A `409 VERSION_ALREADY_PUBLISHED` counts as success only when the sha256 the marketplace reports for that
version equals the release asset's; a different package under the same version fails the job. A `201` whose version
status is `InReview` is reported as a warning and in the job summary: the version is stored but is not offered until a
marketplace administrator publishes it. Any other answer fails the job with the API's error type and detail, printed
inside a stop-commands block so server text cannot start a workflow command.

To retry only the upload for an existing release, run the `Release` workflow by hand (workflow_dispatch) from the tag ref
itself and enter the same tag as the `tag` input. It runs the `publish` job alone, in the `release` environment. The id
`ameriabank` must already be reserved under the official publisher.

A signature does not block a downgrade: to revoke a bad release, remove its public key from `PluginSigning:OperatorKeys`.

## Verifying against the bank

Unit tests cannot prove the assumptions above. With sandbox credentials (`ClientID`, `Username`,
`Password`, and the bank's test cards) set the plugin up in a development Hostpanel with test mode on, then check:

1. `InitPayment` accepts the 11-digit `OrderID` and returns a `PaymentID`.
2. The redirect opens the bank's page in `am`, `ru` and `en`.
3. A successful test payment reads as `OrderStatus` 2 with `00`, with the amount and currency the invoice expects.
4. A declined card reads as declined and an abandoned page stays pending.
5. A full and a partial refund succeed, and a cancel before the day closes succeeds.

## Brand assets

The Ameriabank mark in `assets/icon.svg` and on the marketplace cover is the official mark published by Ameriabank, taken from the logo at https://ameriabank.am/Portals/0/Logo/Ameriabank%20green.svg (from https://ameriabank.am), with its path data and colour unaltered. The name and logo belong to their owner. They are used here only to identify the integration, and they do not mean the owner endorses this plugin. The plugin's licence does not cover the logo.

## License

Proprietary, all rights reserved by Innovayse. See [LICENSE](LICENSE).
