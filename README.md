# Hostpanel Adyen plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

**Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel documentation.

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse. Clients pay an invoice on Adyen's hosted payment page, where Adyen offers the payment methods enabled on the merchant account; the plugin reports the payment's state to the host, expires an unpaid payment link on request and refunds a paid payment. It is an external plugin: a separate .NET class library that references only the published `Hostpanel.Sdk` package.

- Plugin id: `adyen`, type `Payment`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- API: Adyen Checkout API v71, Pay by Link (payment links) and payment modifications, authenticated with the `X-API-Key` header.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Adyen API | Notes |
|---|---|---|
| Start a payment | `POST /paymentLinks` | One non-reusable payment link with the amount in minor units, the merchant account, the order number with the prefix `hostpanel-` as the `reference` (so at most 70 characters of order number, 80 for Adyen), a description (the invoice text, else the order number, cut to 280 characters), the return address as `returnUrl` and a `shopperLocale` when Adyen has one for the payer's language. The payer is redirected to the link's `url`. Only an `adyen.link` or `adyen.com` https address is ever returned to the host. The return address must be an absolute `https` address, the order number 1 to 70 characters and the amount above zero. The `Idempotency-Key` is the SHA-256 digest of the exact request body, so a retry cannot create a second link and a changed request never gets an earlier link back. |
| Read the status | `GET /paymentLinks/{id}` | `completed` (and `paid`, which the status list of the API names beside it) is `Paid`, with the payment reference the webhook recorded as transaction id (the link id while none is recorded) and the link's amount and currency, which the host compares with the invoice, but only when the answer checks out: it is the link that was asked for, its currency is one the plugin knows, and its amount is a whole positive number of minor units that fits a 64 bit integer. Anything else that says `completed` is `Pending` and logs a warning, so it credits nothing. A completed link whose payment reference the webhook has not recorded is still `Paid`, with the link id as transaction id, so the webhook is not needed for settlement; it only makes the transaction id the payment reference, which improves refunds. `active`, `paymentPending` and every unknown status are `Pending`. The status text the host is given is always the documented word of the status the plugin recognised, or `unknown`, never the text Adyen sent. The error code of a refused call (which a declined, unknown link also carries to the host) is kept only when it is at most 32 ASCII letters, digits, hyphens, underscores and dots, and dropped otherwise, so the body of an answer never reaches a log, a message or the host. `expired` is `Declined`, but only when the answer is for the link that was asked for; an answer for another link is `Pending` with a warning. Status words are read exactly as documented, in the documented case: `COMPLETED` or a list such as `active,completed` is unknown, never paid. A link Adyen does not know (HTTP 404) is declined, unless the other environment is set up and knows it: then the plugin raises a clear mode mismatch error, because the payment was made in the other environment. Every other refusal (401, 403, 422, 429) and an outage are raised, never read as a state, so the host asks again. |
| Connection check | `GET /v3/me` on the Management API | `IPluginStatus` reads the API credential behind the key of the current mode for the admin's Test connection: healthy when Adyen accepts the key and an HMAC key is saved, degraded without an HMAC key or when the key lacks the Management API role (403), unavailable when Adyen refuses the key (401), cannot be reached or the mode is not set up. The report is a fixed sentence, never text from Adyen. |
| Cancel | `GET` link, then `PATCH /paymentLinks/{id}` with `status: expired` | Implements `IPaymentCancelPlugin`. Expires only an `active` link. Answers `AlreadyCancelled` for an expired link and `NotCancellable` for a completed, pending or unknown one. When Adyen refuses the update with 422 the link is read again: if it has settled or expired in between, that is the answer, otherwise the refusal is raised. Anything else is raised. |
| Refund | `GET` link, then `POST /payments/{paymentPspReference}/refunds` | Full or partial, in the link's currency, only for a `completed` or `paid` link, never beyond what the link was paid for (together with `AlreadyRefundedMinor`, computed without any sum that could overflow). The host's refund id is the `Idempotency-Key` (its digest) and is also sent as the refund's `reference`: Adyen answers a repeated key with the answer of the first call, so a retry returns the same refund reference and never refunds twice for as long as Adyen keeps the key, which is 7 to 14 days after its first submission (Adyen's documentation of API idempotency); a retry after that is a new refund request. The Checkout API has no list of refunds, so the key is the only guard a retry has. The answer must be `received`, name a refund reference and the payment reference that was refunded; anything else is raised, never reported as done. The refund is made against the transaction id the host kept from the status read, which is the payment reference. A payment recorded by an earlier plugin version holds the link id instead (and an old host holds none), so then the refund is made against the payment reference the webhook recorded (see below). When none is recorded, nothing is sent and the call is raised: for a payment younger than the retention (120 days, counted from the time the link says its status last changed) the message points at the webhook, so the host can retry; for an older one the reference has been removed on purpose and the message says that the refund has to be made in the Adyen Customer Area. |

Amounts: Adyen takes an amount as a whole number of minor units, as the host does, so the amount is passed through as it is, never scaled and never rounded. The currency list holds the currencies whose Adyen minor unit is the ISO 4217 one (including `JPY` with no decimals); currencies Adyen counts differently are left out.

## The webhook, and why it exists

The plugin answers one callback route, `POST /api/plugins/adyen/callback/webhook`, declared as `api.callbacks` with the `endpoints` capability. It changes exactly one thing: for a successful `AUTHORISATION` it records the payment reference (`pspReference`) Adyen reports, under the merchant reference (the order number). A refund is made against that reference, and the Checkout API does not return it when a payment link is read: the `PaymentLinkResponse` of the published OpenAPI description (v71) has no payment reference, the API has no call that lists payments or finds one by merchant reference or link, and Adyen's documentation of payment links says the result of the payment, with the link id, comes in the `AUTHORISATION` webhook. That is why the webhook and the store exist; if Adyen adds a read that returns the reference, both go. It never decides the state of a payment: settlement is the host's polling of the status, which always reads Adyen's own state.

- Only payments the plugin created are recorded: their merchant reference starts with `hostpanel-`. An authorisation of any other payment of the merchant account is acknowledged and ignored, so the store holds one entry per payment of the plugin and nothing else.
- The store is bounded. The host caps a plugin's store at 1000 keys by default (the operator can change it) and refuses a write past it; the SDK's `IPluginStoreAdvanced` adds expiry, listing and an atomic conditional write, but its longest time to live is 30 days (`PluginStoreLimits.MaxTimeToLive`) and a payment reference is needed for 120 days, so the index below stays until the payment flow hands the reference back (it needs `TransactionId` on a refund instruction) or the SDK allows a longer expiry. The plugin keeps one key per payment, found by a digest of the merchant reference, and an index of those digests with the time each was recorded. It records at most 900 payments at a time (so 901 keys, and an index of about 40 thousand characters, under the 65536 the host allows a value), removes an entry 120 days after it was recorded, and answers 503 when 900 are held and none is old enough to go. The 120 days are the plugin's own choice to fit the key cap, not a limit of Adyen.
- **Throughput limit.** 900 payments per 120 days is 7.5 recorded payments a day on average. A merchant who takes more fills the store; from then on each new authorisation is answered 503 until an old entry ages out. Adyen's redelivery period is limited (not checked here), so a payment authorised while the store is full may never be recorded, and its refund then has to be made in the Customer Area. If the host refuses a write anyway, the refusal is not hidden: the delivery is not acknowledged and Adyen delivers it again.
- A delivery body may be at most 256 KiB, checked before it is read as JSON; a larger one is refused with 400.
- The store has no compare and set, so the index is changed by one writer at a time: a process wide lock is held from the first read of the index to the last write, which covers any number of deliveries at once inside one process. The plugin assumes one host process loads it; with two processes a recording at the same instant could drop an index line (its entry would still be found for a refund but would never age out, costing one key). The index is written before the entry it names and an entry is removed before the index stops naming it, so a failed write leaves at worst a listed payment with no entry (it counts toward the 900 until it ages out or the delivery is repeated), never an entry nothing lists. A line of the index that does not read keeps its entry: a readable digest with an unreadable time is given the current time. One recording removes at most 50 aged entries, so a burst that ages out together never holds up one delivery; the rest go with the next recordings. The index exists only because the store has no expiry, no listing by prefix and no conditional write: a plugin store with a time to live, prefix listing or conditional writes would remove the index, the cap on entries and the single writer lock.
- A delivery may hold at most 10 items; a longer one is refused whole.
- The body is read with the member names exactly as the standard webhook documentation spells them, case included
  (`live`, `notificationItems`, `NotificationRequestItem`, `additionalData.hmacSignature`, `amount.value`,
  `amount.currency`, `pspReference`, `originalReference`, `merchantAccountCode`, `merchantReference`, `eventCode`,
  `success`), the way every answer of the API client is read. A member in another case is not read, so such a delivery
  is refused with 400 and nothing is recorded. The names and their case are those of the field lists and sample payloads
  in Adyen's pages on verifying HMAC signatures and on the webhook structure.
- Every item must pass verification before anything is written: the HMAC signature (SHA-256 over the documented fields, key as hexadecimal text, compared in constant time), the `live` flag of the configured mode and the merchant account of the configured mode. One bad item refuses the whole delivery with 400 and writes nothing. A plugin with no merchant account or no usable HMAC key refuses every delivery.
- A verified event that is not a successful authorisation is acknowledged and ignored. The first reference recorded for a merchant reference stays; a different one for the same merchant reference is logged and dropped, so a refund can never be redirected to another payment (also for two deliveries at the same instant, under the single writer above).
- The answer is `[accepted]` with status 200.
- In the Customer Area create a standard webhook for the merchant account, point it at the callback address of the plugin on the host, and copy its HMAC key into the plugin settings. Test and live have their own webhooks and keys.

### Other events

A verified notification that is not an authorisation, a refund, a cancellation, a chargeback (`CHARGEBACK`, `NOTIFICATION_OF_CHARGEBACK`), a request for information (`REQUEST_FOR_INFORMATION`) or a stored payment method (`RECURRING_CONTRACT`), is acknowledged and logged with its event code, its `success` flag and the merchant reference of the plugin's own links. A chargeback, a request for information and a refund or cancellation with `success=false` are logged as warnings, since the SDK gives the plugin no way to hand them to the host. Subscribe the standard webhook to those events too.

### Payer details and the page

The payer's e-mail address (`PaymentInstruction.PayerEmail`) is sent as `shopperEmail`, which decides which methods Adyen offers; a malformed or over long address is dropped. The payer's name (`PayerName`) is sent as `shopperName`, the first word as the first name and the rest as the last name, each cut to 80 characters; a blank name or a single word is not sent, because Adyen needs both names and the plugin invents none. The billing country (`BillingCountry`) is sent as `countryCode` when it is two ASCII letters. The invoice lines (`Lines`) are sent as `lineItems` with the unit price as `amountIncludingTax`, only when every line has a description, a whole quantity from 1 and a unit price above zero, and the lines add up to the amount charged; otherwise none are sent, so the payer never sees an invoice that differs from the charge. Not done: `shopperReference`, the phone number, the tax number and the due date, see below.

## Not covered

### Why Pay by Link and not the Sessions flow

The issue asks for the Checkout Sessions flow (`POST /sessions`) with a hosted page. Adyen's `/sessions` answer carries the session `id` and `sessionData` and no payment page address (https://docs.adyen.com/api-explorer/Checkout/71/post/sessions); the payer pays in Adyen's Drop-in or Components, which a page of the merchant has to load with Adyen's web script and the `sessionData`. Adyen's only hosted page that is reached by a plain address is a payment link (https://docs.adyen.com/unified-commerce/pay-by-link/), which is what this plugin uses, so card data never reaches the panel in either case. The Hostpanel SDK (checked at 3.17.1) cannot carry the Sessions flow: `PaymentSession` returns a redirect address, a form post to an `https` address, or a `BrowserStep` page, and the plugin has no way to publish a page that loads a script. `PluginReply.Raw` is documented for plain acknowledgements, a form post page carries no plugin script, and the host owns the `BrowserStep` page contract. Until the SDK offers a host rendered Drop-in or sessions step, the plugin stays on Pay by Link; the issue should be amended or the SDK extended.

Waiting for the fallback to go: the payment reference store stays only for payments an earlier plugin version reported with the link id as transaction id; a longer `PluginStoreLimits.MaxTimeToLive` (30 days now, 120 needed) if the store stays; a dispute and refund state or a plugin-raised payment event; host support for browser step pages and the `Redirect` reply, for Drop-in and sessions. Not done because they need a live account or an owner decision: Checkout `/sessions` or `/payments` with `/payments/details`, tokenisation and stored payments (`IStoredCredentialPlugin`, and with it `shopperReference`), asking the host to read an order from the webhook (`RequestOrderReadAsync`, which needs the link id in the notification, and Adyen's documentation does not confirm that metadata of a payment link comes back in it), `expiresAt` from the invoice due date, the Disputes API, the tax of a line item, Account Updater, delayed capture and Reports. The Checkout API version `v71` is kept: it is the version this plugin's request and answer shapes were read against.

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
| `link_expiry_days` | number, 1 to 69 | no | How many days a payment link stays open. The link ends at the end of that day in UTC, so a retried creation within a day sends the same moment. Adyen's own default is 24 hours, so an invoice paid later would meet a dead link. Blank or out of range keeps Adyen's default.
| `allowed_payment_methods` | text | no | Payment method types the payment page offers and no others, separated by commas, for example `scheme,ideal`. Types that are not plain lower case words are dropped. Blank offers every method of the merchant account.
| `blocked_payment_methods` | text | no | Payment method types the payment page never offers, separated by commas. Blank hides none.

Every call goes through the SDK's `PluginHttp`: the answer is read only up to 1 MiB with a deadline of 30 seconds for the sending and the reading, and an answer whose final address is not an https address on the host that was called, or that does not report its address at all, is never read or believed. The check of the final host stays, because the HTTP client belongs to the host and the plugin cannot switch redirects off itself; a host that does not follow redirects for plugin clients (SDK 3.7.0 documents that it must not) makes it a second line of defence instead of the only one. The host must not follow redirects for plugin clients: with redirects off the request would never be repeated at another host, and this check would be the second line of defence instead of the only one. Test and live stay apart and fail closed before any call. Test mode calls `https://checkout-test.adyen.com/v71` with the test key only; live mode calls `https://{live_url_prefix}-checkout-live.adyenpayments.com/checkout/v71` with the live key only. An Adyen key carries no marker of its environment, so the plugin refuses the same key saved for both modes, a key that could not be sent as a header value, and a live prefix that could change the host (a dot, a slash, an at sign). Every missing setting of the active mode is named in the error, never the key. Values are trimmed before they are used.

The settings of the inactive mode may stay empty, but when its API key is saved the plugin uses it for one extra look, to tell a payment made in the other environment from one that does not exist.

## Assumptions to verify in the sandbox

These follow Adyen's published OpenAPI description of the Checkout API v71 and its documentation, and have not been run against Adyen from this repository, because the tests never reach the network:

- A payment link read carries no payment reference, so a refund of a payment whose transaction id is the link id depends on the webhook having recorded it. If the webhook is not set up, such refunds are raised with a message saying so.
- A completed, non-reusable link means the whole link amount was paid, so the link's own `amount` is reported as the paid amount. `paid` is listed beside `completed` in the status enum and is treated the same; Adyen's description only names `completed`.
- An unknown link answers HTTP 404. The API description lists no 404 for the link read, so if Adyen answers 422 instead, an unknown link is raised instead of declined until that is confirmed, which never credits anything.
- Adyen answers a repeated idempotency key with the answer of the first call and accepts at most 64 characters (a digest is exactly 64). Adyen's documentation says a key is valid for 7 to 14 days after its first submission, and unique per company account. A retry of the same host refund id after that window is a new refund request, and the plugin cannot see it. The host retries within minutes or hours, Adyen refuses a refund beyond what the payment captured, and the plugin refuses one beyond what the link was paid for together with the refunded total the host reports.
- The key of a create call is the digest of the exact request body, so an instruction repeated word for word inside that window gets the earlier link back, even if that link has since expired. This relies on the host's contract that the order number of a payment instruction is unique per attempt, which makes the body of every attempt differ.
- The live host is `https://{prefix}-checkout-live.adyenpayments.com/checkout/v71`.
- A payment link address is on `adyen.link` or `adyen.com`. A merchant who uses a custom domain for payment links is not served until that domain is allowed here.
- The shopper locales in `AdyenLocales` are accepted by the payment link page.
- `PATCH /paymentLinks/{id}` with `{"status":"expired"}` expires a link that is still active, and answers 422 for one that cannot be.
- The webhook signature scheme and the `live`, `success` and `additionalData.hmacSignature` members are as the standard webhook documentation describes.
- The payment is captured on authorisation, so a refund of an authorised payment is accepted (the plugin does not set `manualCapture`).
- Adyen's minor unit equals the ISO 4217 one for every listed currency.
- `POST /paymentLinks` accepts `shopperName` (first and last name), `countryCode` and `lineItems` (description, quantity
  and `amountIncludingTax`), and does not refuse a link whose line items are sent without tax fields. The plugin sends
  lines only when they add up to the amount, and does not rely on Adyen to check that sum.
- The limits used are 80 characters for each part of `shopperName` and 10000 for a line description. They are taken
  from the documentation and have not been confirmed against Adyen; a text over a limit is cut without splitting a
  character.

## Marketplace listing

The cover and three screenshots are in `screenshots/` (1600 by 1000, WebP) and ship in the package; their editable SVG sources are in `design/`. Only generic example data is shown.

## Brand assets

The plugin icon is Adyen's official square app icon, the green mark from the Adyen website, with only `role="img"` added to the root and a `<title>` element as its first child. The cover and the screenshots show the official Adyen logo, unaltered, which the press kit shows as "Adyen logo on white background". The design sources in `design/` use the path data of the logo in its green, character for character, as one path inside a group whose `transform` only sets the position and size; the cover and the screenshots are rendered from them at 1600 by 1000. `BrandAssetsTests` pins the path data. The press kit is at https://www.adyen.com/press-and-media/presskit. The Adyen name and logo belong to Adyen N.V. and are used here only to identify the service this plugin connects to; they are not licensed under this repository's license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
