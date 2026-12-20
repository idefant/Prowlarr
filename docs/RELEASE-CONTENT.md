# Optional release content

This document defines the release-content contract.

`GET /api/v1/search/content?indexerId=<id>&guid=<exact-search-guid>&includeContent=true`
uses the existing API-key authentication. The GUID must come from an ordinary
search on this instance and resolves only an unexpired cached reference.

Alternatively, a server retaining a search result's page URL may request:

`GET /api/v1/search/content?indexerId=<id>&detailsUrl=<saved-page-url>&includeContent=true`

Supply exactly one of `guid` and `detailsUrl`; mixed, missing or blank references
return 400 before provider lookup or transport. URL-encode either reference.
`detailsUrl` is the saved detail-page URL, not a torrent/download URL. It bypasses
the search cache entirely and works after reference expiry or process restart
without repeating search. The selected indexer's current configuration determines
the supported profile, exact allowed origin, authentication and transport. A saved
URL from another origin/profile, including a previous configured domain, fails
with 422 before transport; a removed indexer returns 404. Same-origin URLs cannot
prove historical membership in a search result: callers retaining references
must enforce their own ownership/access rules. No selectors, cookies or headers
are accepted as API parameters.
The response is JSON `{ "content": "description text", "format": "text" }`, with
`Cache-Control: no-store`. HTML is never returned.

Only this endpoint fetches content. Ordinary search, including ordinary search
with `includeContent=true`, does not fetch detail pages. The existing SearchController
30-minute ReleaseInfo cache is reference-only: it supplies the selected InfoUrl.
There is no content cache. Each successful content request fetches the selected
page again. Expired GUID references return 404; retained `detailsUrl` references
do not expire with that cache. Neither path performs a search or stores content.

Supported profiles are native RuTracker and Cardigann with the exact
`DefinitionFile` identity `rutor`. Rutor definitions requiring login are unsupported
in this bounded version. Other Cardigann definitions remain unchanged.

Only HTTP(S) URLs at the configured origin (scheme, host and port), without user
information or fragments, are accepted. RuTracker paths must be
`/forum/viewtopic.php?t=<positive integer>`; Rutor paths must be
`/torrent/<positive integer>` optionally followed by a slug and trailing slash,
without query parameters. Authenticated HTTP redirects, including same-origin
redirects, are rejected before following them. Use the canonical configured origin.

Requests reuse FetchIndexerResponse, current indexer cookies, encoding, rate
limiting, timeout and configured proxy transport. Rutor also reuses templated
search headers. Native RuTracker can refresh authentication once, using a
same-origin login request with automatic redirects and response-body logging
disabled, and validates the retried detail response again. No download, grab or
magnet extraction is involved. Blocked indexers return 429.

Configured FlareSolverr remains available for GET challenges. The solver receives
only the selected URL and configured proxy settings, without indexer cookies,
credentials, headers or a persistent browser session. Its final URL must equal
the requested detail URL before any returned cookies are used. Only cookies for
the requested host and applicable path are imported; authenticated retry stays
at the validated URL with redirects disabled. Browser navigation is unauthenticated; indexer authentication remains confined
to the original validated URL. Challenges needing
indexer session cookies inside the solver, and challenges on the authentication
POST, return 502. These limitations require live validation before deployment.
Solver response-body logging is disabled. Other indexer requests retain their
existing proxy behavior.

Rutor requires exactly one `table#details` and no duplicate `#details` IDs.
Only the second direct `td` of the first direct `tr` in its first direct `tbody`
is description content. HTML parsing may insert the tbody implicitly. The left
label cell, later rows, later bodies, related releases and nested-table sibling
cells are excluded. A missing or empty first description cell fails; never skip
to another row or fall back to the whole details table. Comment containers,
navigation and download widgets inside that cell are removed. RuTracker requires exactly one
`#topic_main`, an authenticated `#logged-in-username` marker, and a first
`tbody[id^="post_"]` beneath that topic with a numeric post ID, containing
exactly one `.post_body`. A missing or malformed first post fails; the extractor
does not skip it to select a later reply.
Only that first original post is extracted; later replies and navigation are
excluded. Both selectors follow observed detail-page structures. Synthetic
fixtures cover table rows and exclusion boundaries; successful live endpoint
extraction still requires separate validation. Missing, ambiguous or empty selections fail;
there is no whole-page fallback. Scripts, styles, forms, frames, embedded media,
navigation and download/attachment widgets are removed before readable plain text
is produced. Paragraphs/headings retain a blank-line boundary; other block elements,
table rows and explicit line breaks retain a line boundary. Adjacent inline text
stays on the same line, table cells are separated by spaces, and preformatted
technical text retains its line breaks. Horizontal whitespace is normalized and
redundant boundary breaks are merged. HTML source indentation does not create
new paragraphs. The traversal is iterative so deeply nested input does not require
recursive calls. Previously saved flattened descriptions are not reconstructed. Pages above 2 MiB of decoded text are rejected before DOM
parsing; output is limited to 200,000 characters. These are parsing/output bounds,
not streaming download limits. Content fetching makes one attempt and at most
one authentication refresh/retry, plus configured challenge solving. It does not
use the ordinary search retry pipeline. Each initial detail fetch and post-login retry records a query history event
and counts toward the configured query limit; proxy-internal challenge traffic
is not counted separately; the usual asynchronous
history accounting is not an atomic concurrency quota. The endpoint checks the
existing query limit before fetching.

Status codes and stable sanitized error messages:

- 400: missing, false or invalid opt-in, or invalid indexer/reference input (including mixed GUID/URL parameters), before fetch/parse.
- 404: unknown or expired cached reference, or removed indexer.
- 501: unsupported provider or Rutor login definition.
- 422: unsafe detail URL, or missing, ambiguous or empty content structure.
- 429: blocked indexer or upstream rate limit.
- 502: transport/authentication failure, redirect, non-success HTTP response,
  login/challenge/error page, non-HTML response or oversized page/output.

Upstream exception messages, HTML and response bodies must not be included in
endpoint errors or logged by this content path. Negative-page detection is
conservative and cannot establish compatibility with every tracker template.
Synthetic fixtures do not establish live tracker compatibility. Validate selectors
and authentication against isolated configuration before deployment.

Focused verification (after dependency restore, from the repository root):

```sh
dotnet test src/NzbDrone.Core.Test/Prowlarr.Core.Test.csproj --no-restore -m:1 -nr:false -p:SolutionDir="$PWD/src/" -p:RuntimeIdentifiers=linux-x64 --filter FullyQualifiedName~ReleaseContent
dotnet test src/Prowlarr.Api.V1.Test/Prowlarr.Api.V1.Test.csproj --no-restore -m:1 -nr:false -p:SolutionDir="$PWD/src/" -p:RuntimeIdentifiers=linux-x64 --filter FullyQualifiedName~ReleaseContent
```


## Required parser completion gate

A tracker parser is not complete until the actual extracted description has been
validated on representative real pages. Compare the chosen source element with
the API text using an independent normalized-text reference where possible.
Check meaningful identity/description and technical fields inside that element,
and verify that neighboring labels, related releases, recommendations, comments,
menus, advertisements and authentication widgets are absent. Include synthetic
negative controls with plausible media/technical text outside the intended cell
or original post, so an overly broad selector cannot pass accidentally.

HTTP200, a nonempty string, resolution/audio keywords or preserved newlines alone
are insufficient. Record exact selectors, tested templates, positive and negative
assertions and actual results before activation or claiming parser completion.
If boundaries cannot be established, leave the parser unsupported or failing
explicitly; do not broaden extraction to make a test pass.
