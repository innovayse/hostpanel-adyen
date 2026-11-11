# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- Adyen payment gateway plugin published by Innovayse, built against `Hostpanel.Sdk` 3.5.0, manifest version 2.
- Payments through Adyen Pay by Link on the Checkout API v71, with an idempotency key per request, the payer redirected only to an `adyen.link` or `adyen.com` address, and a status read that maps `completed`, the unfinished states and `expired`.
- Cancellation of an unpaid payment by expiring its link (`IPaymentCancelPlugin`), with the three outcomes the host understands.
- Full and partial refunds of a paid payment through the payment modifications endpoint, safe to retry: the host's refund id is the idempotency key and the refund's reference, and a refund beyond what was paid is refused before it is sent.
- A webhook that only records the payment reference a refund needs, from a successful authorisation of a payment the plugin created (its reference starts with `hostpanel-`), after the HMAC signature, the live flag and the merchant account have been verified. It never decides the state of a payment. What it keeps is bounded: an index of the entries with their time, at most 300 payments, an entry removed after 120 days, 503 when the store is full, and at most 10 items per delivery.
- Status words, event codes and the word that expires a link are spelled out as documented and never taken from an enum name; a word that is not exactly a documented one is unknown.
- Failures carry a typed kind, and answers are read only up to 1 MiB and only from the host that was called.
- Separate test and live API keys, merchant accounts and HMAC keys, a live URL prefix checked so it cannot change the host, and a refusal of the same key for both modes, all before any call. Secrets are never logged or put in a message.
- Typed settings with English, Russian and Armenian texts.
- A status read reports `Paid` only when the answer is the link that was asked for, in a known currency, with a whole positive amount; otherwise it is pending and logs a warning. Amounts are never scaled or rounded.
- A link unknown under the environment of the mode but known under the other mode's is raised as a mode mismatch. Refusals other than a missing link are raised.
- The plugin icon, the cover and the screenshots show the official Adyen logo from Adyen's press kit, unaltered, with only `role="img"` and a `<title>` added to the icon.
- Marketplace listing: a cover and three screenshots in `screenshots/`, with their SVG sources in `design/`, shipped in the package. `PluginListingTests` pins the tags, the images and their 1600 by 1000 size.
- Unit tests over a fake HTTP handler, a layer architecture test, the house rules in `rules/`, `ci.yml` and a signed `release.yml`.
