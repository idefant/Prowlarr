# Release-content patch

## Purpose and base

The patch is based on upstream Prowlarr `v3.1.0.5799`. It adds a read-only,
API-key-authenticated request for the description of a release already returned
by this instance's search, using either its cached GUID or retained detail-page URL. Authentication, cookies, configured proxy,
FlareSolverr handling, encoding and query accounting stay inside Prowlarr.
Consumers do not need a second tracker login implementation.

The repository is https://github.com/idefant/Prowlarr.
The default release-content branch contains the patch; upstream references do
not provide this extension. The existing upstream license and notices remain.

## Supported trackers

| Tracker/profile | Description boundary | Authentication |
| --- | --- | --- |
| Rutor, exact Cardigann definition `rutor` | Second direct td in the first direct tr of the first tbody of unique table#details | Public profile without login requirements |
| Native RuTracker | First numeric tbody#post_N under unique #topic_main, exactly one .post_body | Existing configured indexer account/cookies; authenticated-page marker required |

Related Rutor releases, sibling table cells/rows, RuTracker replies, navigation,
forms and download widgets are excluded. Paragraphs and technical line breaks
are retained. Other tracker profiles are unsupported by the content extension
(501); normal upstream search behavior remains available.

## API usage

1. Perform an ordinary authenticated search on the same instance.
2. Retain the selected result's exact indexer ID and GUID server-side. A GUID may
   contain sensitive tracker data and must not enter browser payloads or logs.
3. Explicitly request:

```text
GET /api/v1/search/content?indexerId=<id>&guid=<url-encoded-exact-search-guid>&includeContent=true
X-Api-Key: <Prowlarr API key>
```

For a retained result after cache expiry or restart, replace `guid` with
`detailsUrl=<url-encoded-saved-page-url>`. Supply exactly one reference parameter.
This path uses the current indexer configuration without another search. Removed
indexers return 404; changed origins or invalid detail paths return 422.

The response is `{ "content": "cleaned description text", "format": "text" }`
with no-store. There is no HTML response and no automatic detail-page acquisition
in ordinary search, even if includeContent is sent to ordinary search. Missing,
false or malformed opt-in returns400 before acquisition. GUID references expire with
the existing30-minute search cache; missing GUID references return404. Saved URL
references are independent of this cache. The cache holds
references, not content; repeated content requests fetch again. Saved URLs must match the configured origin and fixed supported detail path;
no arbitrary fetch, selector, cookies or headers are accepted from the caller.

Use a normal HTTP client and X-Api-Key header; do not put real API keys, GUIDs or
passkeys into shell examples, repository files, browser URLs or access logs.
The complete status/error contract is in [RELEASE-CONTENT.md](RELEASE-CONTENT.md).

## Changes in this patch

- Optional IReleaseContentProvider capability, implemented by the supported
  native/Cardigann providers without changing their normal search API.
- Cached-release or retained detail-URL resolution and explicit opt-in endpoint in SearchController.
- Same configured origin and fixed detail-path checks before authenticated
  transport; redirects rejected; safe sanitized errors without upstream HTML.
- Existing query limits/history accounting for detail acquisition and retries.
- Guarded authentication refresh and proxy flow, suppressing sensitive HTTP-body
  logging. A fresh unauthenticated GET challenge probe may use FlareSolverr;
  indexer credentials/session are not passed into that browser request.
- Profile-specific content boundaries and iterative plain-text extraction with
  paragraph/line preservation and input/output bounds.
- Focused synthetic tests, Docker overlay recipe and a required independent
  source-content boundary gate before claiming parser completion.

## Limits and guarantees

Only the documented matching stable source/base-image combination is validated.
The optional local image overlays compiled managed assemblies onto the pinned
matching LinuxServer image, preserving its runtime and UI. It is not a generic
binary patch for newer upstream versions. Build instructions and test commands
are in [RELEASE-CONTENT-BUILD.md](RELEASE-CONTENT-BUILD.md). No prebuilt image or
container registry publication is implied by this repository.

URLs must match the configured scheme, host, port and supported detail path.
Authenticated redirects are rejected. Login/challenge pages, missing or ambiguous
content structures and unsupported authentication-dependent browser challenges
fail explicitly. Existing configured accounts and network reachability are still
required; a FlareSolverr sidecar does not supply tracker credentials or guarantee
challenge success. Decoded HTML is limited to2MiB before DOM parsing and output
to200000characters; these are parsing/output bounds, not a streaming-bandwidth
quota. Application consumers may impose stricter limits.

This extension does not grab torrents, download media, choose releases, change
user libraries or configure tracker accounts. Its transport/extraction tests do
not establish tracker truthfulness or semantic accuracy of downstream models.

## Acceptance and development

Follow [AGENTS.md](../AGENTS.md) and the normative
[content contract](RELEASE-CONTENT.md). The functional contract takes precedence
over implementation. New tracker support requires explicit profile code,
fixtures with positive/negative boundary controls and real source-element
comparison. HTTP200, technical keywords or newlines alone are insufficient.
See [validation status](VALIDATION.md) for verified scope and limitations.
