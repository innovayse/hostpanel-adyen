# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.4.0]

### Changed

- Built on Hostpanel.Sdk 3.19.0; minHostVersion 0.12.0.
- Docs: the README states why the plugin uses Pay by Link and not the Checkout Sessions flow.

## [1.3.2]

### Fixed

- `minHostVersion` is now 0.10.0, the first host release that ships Hostpanel.Sdk 3.11.0. The marketplace refuses a
  package whose minimum host is older than that, so the earlier value of 0.8.0 could not be published.

## [1.3.1]

### Changed

- The listing icon is now the brand's official square app icon instead of a wide wordmark, so it stays readable at small sizes and on dark backgrounds.

## [1.3.0]

### Changed

- A paid link is now reported `Paid` with the payment reference (`pspReference`) the webhook recorded as its transaction id, so the host keeps it and passes it back on a refund (`RefundInstruction.TransactionId`, SDK 3.11.0). A link whose reference is not recorded is still `Paid`, with the link id as before, so an install without the webhook settles as it did. The transaction id of a payment therefore moves from the link id to the `pspReference` once the webhook records it. The webhook only improves refunds. The refund no longer waits for the plugin store when the host holds the reference. This needs host 0.8.0, which is the new `minHostVersion`.
- A refund whose transaction id is blank or is the link id, which is what payments recorded by 1.2.0 and earlier hold, still reads the payment reference from the plugin store as before.
- TODO for a later release: when no payment recorded by 1.2.0 or earlier can still be refunded, remove the payment reference store fallback, the `PaymentReferenceExpired` and `PaymentReferenceMissing` failures and the 120 day retention.

### Added

- The payer's name is sent as `shopperName` (first word as first name, the rest as last name; not sent for a blank or single word name), the billing country as `countryCode` (two letters only), and the invoice lines as `lineItems` when every line is whole and valid and the lines add up to the amount charged.

### Not done

- Asking the host to read an order when the webhook arrives (`RequestOrderReadAsync`): it needs the link id in the notification, and Adyen's documentation does not confirm that the metadata of a payment link comes back in it.
- Stored payment methods, `shopperReference`, the due date as link expiry and the phone number: not confirmed in Adyen's documentation, or they need the stored payment method work.

## [1.2.0]

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.11.0. Behaviour is unchanged.
- Adyen takes a whole number of minor units, as the host does, so the plugin has no minor unit table or decimal text conversion to replace with the SDK's `PluginMoney`. The list of currencies it offers stays in the plugin.

## [1.1.0]

### Added

- `link_expiry_days` setting: how many days a payment link stays open (`expiresAt`, the end of that day in UTC). Adyen's own default of 24 hours left an invoice paid later with a dead link. Blank keeps Adyen's default.
- `allowed_payment_methods` and `blocked_payment_methods` settings, sent as `allowedPaymentMethods` and `blockedPaymentMethods` on the link.
- The payer's e-mail address (`PaymentInstruction.PayerEmail`) is sent as `shopperEmail`.
- `IPluginStatus`: the admin's Test connection reads the API credential behind the key from the Management API (`GET /v3/me`) and reports healthy, degraded or unavailable with a fixed sentence.
- The webhook reads `REFUND`, `CANCELLATION`, `CHARGEBACK`, `NOTIFICATION_OF_CHARGEBACK`, `REQUEST_FOR_INFORMATION` and `RECURRING_CONTRACT`. They are acknowledged, write nothing and are logged, as warnings for a chargeback, a request for information and a refund or cancellation that did not succeed.

### Changed

- The check that looks for a payment link in the other mode, and the refusal of one key saved for both modes, moved out of `AdyenPaymentGateway` into `AdyenOtherModeCheck`.
- The README no longer says the plugin store has no expiry: the SDK's `IPluginStoreAdvanced` has one, and the real limit is its 30 day maximum, which is why the payment reference store stays for now. It also describes the HTTP handling as the SDK's `PluginHttp`, which the client already used.

## [1.0.1]

### Changed

- Built against `Hostpanel.Sdk` 3.7.0 (the pin moved from 3.5.0).
- The API client uses the SDK `PluginHttp` for the bounded call, the bounded read of the body and the check of the host
  that answered, and no longer keeps its own copies. A refused or dropped connection, a body over 1 MiB, a call past its
  deadline and an answer from another host arrive as a `PluginHttpException` and are mapped to the plugin's own failure
  kinds in one place. The warning for such a failure now names the fault instead of the exception type. The tests drop
  those of the removed helpers and add `PluginHttpContract.AssertRedirectIsNotFollowedAsync`.
- On a store with the advanced capabilities the entry of each payment is written with `SetIfAbsentAsync` and no time to
  live, and a refused write over the host quota ends the recording as store full, answered 503. The index, the
  retention of 120 days and the ceiling of 900 payments are unchanged.
- The webhook body is read with the exact member names of Adyen's standard webhook documentation, in the case the
  documentation shows, the way every answer of the API client already was. A member written in another case is no longer
  matched loosely, so a delivery that spells one differently is refused with 400.

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- Adyen payment gateway plugin published by Innovayse, built against `Hostpanel.Sdk` 3.5.0, manifest version 2.
- Payments through Adyen Pay by Link on the Checkout API v71, with an idempotency key per request, the payer redirected only to an `adyen.link` or `adyen.com` address, and a status read that maps `completed`, the unfinished states and `expired`.
- Cancellation of an unpaid payment by expiring its link (`IPaymentCancelPlugin`), with the three outcomes the host understands.
- Full and partial refunds of a paid payment through the payment modifications endpoint, safe to retry: the host's refund id is the idempotency key and the refund's reference, and a refund beyond what was paid is refused before it is sent.
- A webhook that only records the payment reference a refund needs, from a successful authorisation of a payment the plugin created (its reference starts with `hostpanel-`), after the HMAC signature, the live flag and the merchant account have been verified. It never decides the state of a payment. What it keeps is bounded: one key per payment and an index of them with their time, at most 900 payments (901 keys, under the host's default of 1000), an entry removed after 120 days, 503 when the store is full (a throughput of 7.5 recorded payments a day on average, stated in the readme), at most 10 items and 256 KiB per delivery, one writer at a time for the index, the index written before the entry it names and an entry removed before the index stops naming it.
- Status words, event codes and the word that expires a link are spelled out as documented and never taken from an enum name; a word that is not exactly a documented one is unknown.
- Failures carry a typed kind, with a rate limit (429) and a server failure (500 and above) told apart from a refusal, a body that breaks mid stream counted as a connection failure, the call timeout run on an injected clock, and no inner exception kept. Answers are taken with their headers first and read only up to 1 MiB (a `Content-Length` over the limit is refused unread, an answer of unknown length is given up on at the limit), and only from the host that was called; an answer that does not say where it came from is refused. The error code of a failed call is kept only when it is a short plain token, and the status text given to the host is always a documented word or `unknown`.
- Separate test and live API keys, merchant accounts and HMAC keys, a live URL prefix checked so it cannot change the host, and a refusal of the same key for both modes, all before any call. Secrets are never logged or put in a message.
- Typed settings with English, Russian and Armenian texts.
- A status read reports `Paid` only when the answer is the link that was asked for, in a known currency, with a whole positive amount; otherwise it is pending and logs a warning. Amounts are never scaled or rounded.
- A link unknown under the environment of the mode but known under the other mode's is raised as a mode mismatch. Refusals other than a missing link are raised.
- The plugin icon, the cover and the screenshots show the official Adyen logo from Adyen's press kit, unaltered: the icon is the press kit file "Adyen logo on white background" with only `role="img"` and a `<title>` added, and the design sources place the same path data unchanged. `BrandAssetsTests` pins the path data.
- Marketplace listing: a cover and three screenshots in `screenshots/`, with their SVG sources in `design/`, shipped in the package. `PluginListingTests` pins the tags, the images and their 1600 by 1000 size.
- A refund of a payment older than the retention, whose reference has been removed, is refused with its own failure kind and a message that names the age and the Customer Area; a younger payment with no recorded reference points at the webhook.
- Unit tests over a fake HTTP handler, a layer architecture test, the house rules in `rules/`, `ci.yml` and a signed `release.yml`.
