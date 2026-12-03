# Changelog

All notable changes to this plugin are documented in this file. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.3.0] - 2026-12-03

A minor release; `minHostVersion` is now 0.12.0 and the SDK moves from 3.11.0 to 3.19.0.

### Added

- A payment carries the `Timeout` of `InitPayment`, worked out from the invoice's due moment (`PaymentInstruction.DueAt`): the time left in seconds, at most 20 minutes, and left out when the invoice has less than a minute left or no deadline.
- A payment the bank reversed (order status 3) is reported as `GatewayPaymentState.Reversed` instead of declined, so the host can reopen an invoice it had settled. A stored card charge that ends reversed is still declined.
- The build now fails on a missing summary of any member, private ones included (`SA1600`, `stylecop.json`).

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.19.0; the manifest declares `sdkPackageVersion` 3.19.0 and `minHostVersion` 0.12.0, the first host release with that SDK.

### Not done

- Two stage payments (`ConfirmPayment`) and the authorized and refunded payment states need a capture contract and more states in the SDK, which 3.19.0 does not have (innovayse/hostpanel-sdk#95). A refunded order stays declined.
- Shared helpers for description sanitising and the refund skip are not in the SDK, so the copies stay here.
- Confirming the README's assumptions against the sandbox needs a live account.

## [1.2.0] - 2026-11-21

A minor release; `minHostVersion` is now 0.8.0 and the SDK moves from 3.7.0 to 3.11.0.

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.11.0.
- `minHostVersion` is now 0.8.0, the first host release that ships `Hostpanel.Sdk` 3.11.0. The plugin uses `PluginMoney` from the SDK, which a host with an older SDK does not have, so it would fail on such a host.
- Amounts are converted between minor and major units with `PluginMoney` of the SDK, using the decimals of the currency, instead of a fixed factor of 100. The four currencies the plugin offers all have two decimals, so nothing changes for them. The conversion to and from the decimal number the bank sends stays in the plugin, because the bank's API carries amounts as numbers and not as text.
- The `RefundAsync(string, long, CancellationToken)` override stays, because the plugin really refunds through it.

## [1.1.0] - 2026-11-20

### Added

- Saved cards for renewals. The plugin implements the stored credential capability and declares `storedCredentials`. A payment that asks to save the card sends the client reference as the `CardHolderID` on `InitPayment`, so the bank binds the card on that payment, and the paid status reports the saved method with the last four digits and the expiry. A later invoice is charged to the binding with `MakeBindingPayment`, without the payer. The bank's order id is derived from the host's idempotency key and checked with `GetPaymentId` first, so a repeated key answers the earlier charge and never charges twice. A charge that needs a 3-D Secure step answers the action required outcome with the bank's payment page, and the settled outcome is read later. A lookup that the bank refuses, such as one with refused credentials, now fails instead of reading as a charge that never happened, so the host cannot charge twice because of it. Only the bank's unknown order code (assumed to be 12, see the README) means not found. `GetBindings` lists the card of a client and `DeactivateBinding` removes it. A card cannot be saved on its own, only within a payment, so starting a standalone save is refused.

### Changed

- The mapping of payment details to a paid, pending or declined status moved to one class that the hosted page flow and the stored card charge both use.
- The address of the hosted payment page is built in the Domain and no longer belongs to the bank port. Operation names used in messages come from one Domain list that the endpoint addresses are built from, so Application no longer reads Infrastructure constants beyond composing the client.
- Both refund overloads send the refund through one method. The overload without a refund record cannot tell a retry from a new partial refund, so it still does not skip.
- `GetPaymentDetails` throws a gateway failure when the answer has no order status and an error code, in the client, so every caller reads the refusal the same way.
- The cancel tests live in their own file.

### Not done

- Two stage payments, a payment timeout and the new payment states need changes in the SDK. Checking the assumptions in the README against the sandbox needs a live account.

## [1.0.4] - 2026-11-12

### Changed

- Built against `Hostpanel.Sdk` 3.7.0.
- Every call to the bank goes through the SDK's `PluginHttp`: it runs under a 30 second deadline, reads the answer bounded to 1 MiB, and checks that the answer came from the host the request was sent to. A refused or dropped connection, a timeout, an oversized answer and an answer from another host are all reported as a transport failure, mapped in one place. The hand written connection fault wrapping, deadline handling and final address check are removed, and the redirect answer is still refused.
- The gateway no longer clamps the timeout of the factory's HTTP client, because the deadline of the call replaces it.
- Long lines in the gateway, the amount helper and their tests are wrapped to 120 characters, and long one line summaries are block XML docs.

### Tests

- `PluginHttpContract.AssertRedirectIsNotFollowedAsync` runs against the client the host gives a plugin. Tests for an oversized answer and for a dropped connection are added.

## [1.0.3] - 2026-11-12

### Fixed

- A deposited payment is reported as paid only when the bank states a positive deposited or approved amount in a currency the plugin charges in. An amount finer than a luma is no longer rounded, it is unknown. Otherwise the payment stays pending and a warning is logged, so the host never settles an invoice on an amount or currency it cannot check.

## [1.0.2] - 2026-11-11

### Added

- Marketplace listing: three screenshots (a branded hero with the official logo, the settings screen and the invoice payment screen) in `screenshots/`, shipped in the package next to the cover. The editable sources are in `design/`. Only generic example data is shown.
- The manifest is complete for the marketplace: `minHostVersion` 0.4.0 (the host range), `permissions` (an empty list: the plugin needs no process, raw socket, reflection emit, native or file system access), `license` (Proprietary), `documentationUrl` and `supportUrl`. `ReleaseMetadataTests` pins these members.
- `CHANGELOG.md` is shipped inside the signed package, so the marketplace reads the release notes of each version from its `## [x.y.z]` section. The release workflow stops when the tagged version has no such section of at least 10 characters, and `ReleaseMetadataTests` checks the same in the tests.

## [1.0.1] - 2026-11-08

### Added

- Marketplace listing: `tags` in `plugin.json` (payments, cards, armenia, bank) and a cover image. The cover is `screenshots/ameriabank-cover.webp`, which the package carries in its `screenshots` folder so the marketplace shows it; its editable source is `design/ameriabank-cover.svg`. The package check and the release staging now include it, and `PluginListingTests` pins the tags and the image.
- The release workflow uploads the signed package to the plugin marketplace after the GitHub release, under the plugin id `ameriabank`. It needs the `HOSTPANEL_PLUGINS_API_KEY` environment secret and the `HOSTPANEL_PLUGINS_API_URL` variable (organization or repository level, an `innovayse.com` https origin with no path, port or user info) and refuses to run without them. A re-run reuses the existing release and uploads its signed zip, treats an already published version as success only when the sha256 matches, and a manual run with a tag input retries just the upload.
- The gateway implements `IPaymentCancelPlugin`: `CancelPayment` answers `Cancelled`; after a refusal one
  `GetPaymentDetails` tells `AlreadyCancelled` (reversed) from `NotCancellable` (deposited, refunded or declined), so a
  repeated cancel never fails. Any other refusal, and every transport failure, is thrown.
- English, Russian and Armenian texts and input placeholders for every setting in `plugin.json`.
- The return address is checked before the bank is called: it must be an absolute `https` address without credentials.
- A redirect answer to a call that carries credentials is refused.

### Changed

- The plugin icon is now the official Ameriabank mark (the rounded square with the arch, in the brand green) instead of the text placeholder.
- Built against `Hostpanel.Sdk` `[3.0.0]` (the package was `Innovayse.SDK`); `nuget.config` keeps nuget.org as the only
  active source and carries a commented-out local source for verifying an unreleased SDK.
- `RefundAsync(RefundInstruction, CancellationToken)` is implemented. The vPOS `RefundPayment` call has no idempotency
  key, so the host's `RefundId` is not sent. `GetPaymentDetails` is read first and the refund is skipped when its
  `RefundedAmount` is at least `AlreadyRefundedMinor + AmountMinor` of the instruction, so a retry is skipped and a later
  smaller partial refund is sent. Without a `RefundedAmount` in the answer the bank refusing a refund beyond the
  refundable amount is the only protection. A status that cannot be read throws and nothing is refunded.
- `CancelPaymentAsync` now returns the SDK's `PaymentCancelResult` instead of nothing.
- Only the bank's response code is logged on a refusal; its message text is not.
- The host's order number must be in the format `INV<invoiceId>-<ten digit second>`; any other text is refused, which is
  what makes two distinct order numbers give two distinct `OrderID` values.
- A paid status reports no amount when the bank sent neither a deposited nor an approved amount, instead of the
  registered one.
- A description cut to the length limit no longer splits a surrogate pair.
- The vendor types (payment details, init request, client, options, exception, failure kind) are internal to the plugin.
- `release.yml` keeps the signing secrets in the signing step only and refuses a tag whose commit is not on `main`.

- The code is organised in three layers (Domain, Application, Infrastructure) under the namespace
  `Innovayse.Hostpanel.Plugins.Ameriabank`, and the manifest entry point names the new type. The plugin is published by Innovayse,
  the manifest author is Innovayse and the repository is proprietary.
- Central package versions, the shared `.editorconfig`, a layer architecture test, the house rules in `rules/`,
  `ci.yml` and a `release.yml` that signs with a signer pinned by `HOSTPANEL_SIGNER_REF`.

## [1.0.0]

### Added

- Ameriabank vPOS 3.x payment gateway plugin built against `Innovayse.SDK` 2.0.0, manifest version 2.
- Typed settings: client id, API username, API password (secret), test mode and currency.
- `InitPayment` and the hosted payment page redirect, `GetPaymentDetails` as the only confirmation of a payment,
  `RefundPayment`, and `CancelPayment` as an extra public method.
- Unit tests over a fake HTTP handler, and a manifest test that pins `plugin.json` to the code.
- CI workflow, and a tag workflow that builds, tests, packs and signs the package in a protected environment.
