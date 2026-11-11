# Hostpanel Adyen plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

**Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel documentation.

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse. Clients pay an invoice on Adyen's hosted payment page, where Adyen offers the payment methods enabled on the merchant account; the plugin reports the payment's state to the host, expires an unpaid payment link on request and refunds a paid payment. It is an external plugin: a separate .NET class library that references only the published `Hostpanel.Sdk` package.

- Plugin id: `adyen`, type `Payment`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.5.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- API: Adyen Checkout API v71, Pay by Link (payment links) and payment modifications, authenticated with the `X-API-Key` header.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Adyen API | Notes |
|---|---|---|
| Start a payment | `POST /paymentLinks` | One non-reusable payment link with the amount in minor units, the merchant account, the order number with the prefix `hostpanel-` as the `reference` (so at most 70 characters of order number, 80 for Adyen), a description (the invoice text, else the order number, cut to 280 characters), the return address as `returnUrl` and a `shopperLocale` when Adyen has one for the payer's language. The payer is redirected to the link's `url`. Only an `adyen.link` or `adyen.com` https address is ever returned to the host. The return address must be an absolute `https` address, the order number 1 to 70 characters and the amount above zero. The `Idempotency-Key` is the SHA-256 digest of the exact request body, so a retry cannot create a second link and a changed request never gets an earlier link back. |
| Read the status | `GET /paymentLinks/{id}` | `completed` (and `paid`, which the status list of the API names beside it) is `Paid`, with the link id as transaction id and the link's amount and currency, which the host compares with the invoice, but only when the answer checks out: it is the link that was asked for, its currency is one the plugin knows, and its amount is a whole positive number of minor units that fits a 64 bit integer. Anything else that says `completed` is `Pending` and logs a warning, so it credits nothing. `active`, `paymentPending` and every unknown status are `Pending`. `expired` is `Declined`, but only when the answer is for the link that was asked for; an answer for another link is `Pending` with a warning. Status words are read exactly as documented, in the documented case: `COMPLETED` or a list such as `active,completed` is unknown, never paid. A link Adyen does not know (HTTP 404) is declined, unless the other environment is set up and knows it: then the plugin raises a clear mode mismatch error, because the payment was made in the other environment. Every other refusal (401, 403, 422, 429) and an outage are raised, never read as a state, so the host asks again. |
| Cancel | `GET` link, then `PATCH /paymentLinks/{id}` with `status: expired` | Implements `IPaymentCancelPlugin`. Expires only an `active` link. Answers `AlreadyCancelled` for an expired link and `NotCancellable` for a completed, pending or unknown one. When Adyen refuses the update with 422 the link is read again: if it has settled or expired in between, that is the answer, otherwise the refusal is raised. Anything else is raised. |
| Refund | `GET` link, then `POST /payments/{paymentPspReference}/refunds` | Full or partial, in the link's currency, only for a `completed` or `paid` link, never beyond what the link was paid for (together with `AlreadyRefundedMinor`, computed without any sum that could overflow). The host's refund id is the `Idempotency-Key` (its digest) and is also sent as the refund's `reference`: Adyen answers a repeated key with the answer of the first call, so a retry returns the same refund reference and never refunds twice for as long as Adyen keeps the key (see the assumptions below for how long, and what a retry after that does). The Checkout API has no list of refunds, so the key is the only guard a retry has. The answer must be `received`, name a refund reference and the payment reference that was refunded; anything else is raised, never reported as done. The refund is made against the payment reference the webhook recorded (see below); when none is recorded yet, nothing is sent and the call is raised so the host retries. |

Amounts: Adyen takes an amount as a whole number of minor units, as the host does, so the amount is passed through as it is, never scaled and never rounded. The currency list holds the currencies whose Adyen minor unit is the ISO 4217 one (including `JPY` with no decimals); currencies Adyen counts differently are left out.

## The webhook, and why it exists

The plugin answers one callback route, `POST /api/plugins/adyen/callback/webhook`, declared as `api.callbacks` with the `endpoints` capability. It changes exactly one thing: for a successful `AUTHORISATION` it records the payment reference (`pspReference`) Adyen reports, under the merchant reference (the order number). A refund is made against that reference, and the Checkout API does not return it when a payment link is read. It never decides the state of a payment: settlement is the host's polling of the status, which always reads Adyen's own state.

- Only payments the plugin created are recorded: their merchant reference starts with `hostpanel-`. An authorisation of any other payment of the merchant account is acknowledged and ignored, so the store holds one entry per payment of the plugin and nothing else.
- The store is bounded. The host caps a plugin's store at a fixed number of keys (a thousand at the time of writing) and refuses a write past it. The plugin keeps an index of its entries with the time each was recorded, records at most 300 payments at a time, removes an entry after 120 days, and answers 503 (so Adyen delivers again) when 300 are held and none is old enough to go. A refund of a payment older than 120 days needs the payment reference from the Customer Area, which the plugin cannot take. If the host refuses a write anyway, the refusal is not hidden: the delivery is not acknowledged and Adyen delivers it again.
- A delivery may hold at most 10 items; a longer one is refused whole.
- Every item must pass verification before anything is written: the HMAC signature (SHA-256 over the documented fields, key as hexadecimal text, compared in constant time), the `live` flag of the configured mode and the merchant account of the configured mode. One bad item refuses the whole delivery with 400 and writes nothing. A plugin with no merchant account or no usable HMAC key refuses every delivery.
- A verified event that is not a successful authorisation is acknowledged and ignored. The first reference recorded for a merchant reference stays; a different one for the same merchant reference is logged and dropped, so a refund can never be redirected to another payment. The store has no compare and set, so this holds exactly for deliveries that follow one another, which is how Adyen sends them; two deliveries at the same instant that name two different references for one payment could let the later one win. Recording is also not atomic with the index: a failure between the two writes leaves one unlisted entry that costs a key.
- The answer is `[accepted]` with status 200.
- In the Customer Area create a standard webhook for the merchant account, point it at the callback address of the plugin on the host, and copy its HMAC key into the plugin settings. Test and live have their own webhooks and keys.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | Which environment is used. An empty value means test; any other value is refused, so a typo cannot reach live money. |
| `currency` | select (24 currencies) | yes | The one currency the plugin charges in. The host offers Adyen only for invoices in this currency. |
| `test_api_key` | secret | for test mode | The API key of the test Customer Area. Stored encrypted by the host and never logged. |
| `test_merchant_account` | text | for test mode | The merchant account of the test Customer Area. |
| `test_hmac_key` | secret | for the test webhook | The HMAC key of the test standard webhook, in hexadecimal. |
| `live_api_key` | secret | for live mode | The API key of the live Customer Area. |
| `live_merchant_account` | text | for live mode | The merchant account of the live Customer Area. |
| `live_hmac_key` | secret | for the live webhook | The HMAC key of the live standard webhook, in hexadecimal. |
| `live_url_prefix` | text | for live mode | The live URL prefix of the company account (Developers, API URLs). Letters, digits and hyphens only, at most 40 characters. |

Answers are read only up to 1 MiB. The HTTP client belongs to the host and follows redirects on its own, which the plugin cannot switch off; an answer whose final address is not an https address on the host that was called is never read or believed, but the repeated request itself cannot be stopped from here. Test and live stay apart and fail closed before any call. Test mode calls `https://checkout-test.adyen.com/v71` with the test key only; live mode calls `https://{live_url_prefix}-checkout-live.adyenpayments.com/checkout/v71` with the live key only. An Adyen key carries no marker of its environment, so the plugin refuses the same key saved for both modes, a key that could not be sent as a header value, and a live prefix that could change the host (a dot, a slash, an at sign). Every missing setting of the active mode is named in the error, never the key. Values are trimmed before they are used.

The settings of the inactive mode may stay empty, but when its API key is saved the plugin uses it for one extra look, to tell a payment made in the other environment from one that does not exist.

## Assumptions to verify in the sandbox

These follow Adyen's published OpenAPI description of the Checkout API v71 and its documentation, and have not been run against Adyen from this repository, because the tests never reach the network:

- A payment link read carries no payment reference, so a refund depends on the webhook having recorded it. If the webhook is not set up, refunds are raised with a message saying so.
- A completed, non-reusable link means the whole link amount was paid, so the link's own `amount` is reported as the paid amount. `paid` is listed beside `completed` in the status enum and is treated the same; Adyen's description only names `completed`.
- An unknown link answers HTTP 404. The API description lists no 404 for the link read, so if Adyen answers 422 instead, an unknown link is raised instead of declined until that is confirmed, which never credits anything.
- Adyen answers a repeated idempotency key with the answer of the first call and accepts at most 64 characters (a digest is exactly 64; the OpenAPI description states only that limit). How long Adyen keeps a key is not stated there; the documentation is understood to say a month or more. A retry of the same host refund id after that window would be a new refund request, and the plugin cannot see it. The host retries within minutes or hours, Adyen refuses a refund beyond what the payment captured, and the plugin refuses one beyond what the link was paid for together with the refunded total the host reports.
- The live host is `https://{prefix}-checkout-live.adyenpayments.com/checkout/v71`.
- A payment link address is on `adyen.link` or `adyen.com`. A merchant who uses a custom domain for payment links is not served until that domain is allowed here.
- The shopper locales in `AdyenLocales` are accepted by the payment link page.
- `PATCH /paymentLinks/{id}` with `{"status":"expired"}` expires a link that is still active, and answers 422 for one that cannot be.
- The webhook signature scheme and the `live`, `success` and `additionalData.hmacSignature` members are as the standard webhook documentation describes.
- The payment is captured on authorisation, so a refund of an authorised payment is accepted (the plugin does not set `manualCapture`).
- Adyen's minor unit equals the ISO 4217 one for every listed currency.

## Marketplace listing

The cover and three screenshots are in `screenshots/` (1600 by 1000, WebP) and ship in the package; their editable SVG sources are in `design/`. Only generic example data is shown.

## Brand assets

The plugin icon, the cover and the screenshots show the official Adyen logo, unaltered: the logo on white background file as the icon (only `role="img"` and a `<title>` added) and the paths of the official logo in its green, placed unchanged, on the cover, the screenshots and the hero. It comes from Adyen's press kit, https://www.adyen.com/press-and-media/presskit (logoset: "Adyen logo on white background" and "Adyen logo on dark background"). The Adyen name and logo belong to Adyen N.V. and are used here only to identify the service this plugin connects to; they are not licensed under this repository's license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
