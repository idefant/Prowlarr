# Validation status

The focused Linux test-project builds succeed with analyzers enabled.
All 93 focused release-content checks pass: 66 core and 27 API tests.
These are bounded synthetic extraction/transport/API checks, not the complete
upstream regression suite.

## Saved detail URLs

The optional `detailsUrl` contract is covered with an empty release cache and a
fresh controller/cache manager, independent of prior search state. Repeated
requests fetch again without populating the release cache or invoking search.
Missing, blank and mixed references (including an empty GUID query parameter),
missing/false/invalid opt-in and removed indexers are rejected. Both supported
providers reject foreign origins and wrong detail paths before transport. The
existing GUID, transport/authentication/proxy and content-boundary regression
checks continue to pass.

These focused unit checks use a fresh controller to model lost process-local
search state. Actual isolated daemon restarts are verified separately below.
No live tracker or production-instance validation is claimed for this contract addition. The previously recorded
live description-boundary evidence below applies to the unchanged extractors.

## Description boundaries

The previous Rutor profile selected the entire details table, which incorrectly
included related-release rows. Prior HTTP/keyword/newline checks did not detect
that contamination and are not sufficient to establish parser correctness.
The profile now selects only the second direct td in the first direct row of the
first tbody of the unique details table. Missing or empty structure fails without
skipping to another row. Fixtures include meaningful media text in excluded label,
related-release, nested-table and later-body locations. RuTracker retains its
bounded original-post profile.

An independent live content gate passes all eight saved pages: five Rutor pages
across two works and three RuTracker regression pages. For each Rutor page, the
API text exactly matches an independently extracted source-cell reference after
whitespace normalization (SHA256 and length), and related-release markers are
absent. Checking only the marker is insufficient: an offline negative control with
foreign release text but no related-release heading fails the reference check.
All eight responses have the required plain-text shape, nonempty bounded content,
preserved newlines and no-store. All 24 missing/false/invalid opt-in controls return
400, both unknown-reference controls return404, and all three ordinary search
responses omit content. No model, torrent or media request was needed.

The mandatory acceptance requirements are in the
[parser completion gate](RELEASE-CONTENT.md#required-parser-completion-gate).

## Scope

Compatibility remains limited to native RuTracker and the exact non-login
Cardigann rutor profile. These pages establish their observed description
boundaries and templates, not every mirror or future page variation. The live
gate did not deliberately expire authentication, force a new browser challenge,
inspect a live solver payload or saturate query limits. Other providers and
unsupported authentication-dependent browser challenges remain outside the
contract. Existing saved evidence is not rewritten or reannotated automatically.

## Actual isolated daemon restarts

`verify-content-restart.py` passes with the matching Console and Mono Linux build
(zero build warnings/errors). Three distinct daemon processes share a synthetic
temporary database; two actual restarts precede successful requests using saved
`detailsUrl` references for both Rutor and RuTracker. No ordinary search is issued.
There are four successful detail requests and four deliberately rejected redirect
responses, zero tracker search requests and zero redirect-target requests.
No-key requests return401; missing/false/malformed opt-in and mixed references
return400; missing indexers and uncached GUIDs return404; foreign origins/wrong
paths return422; authenticated redirects return502. Both response texts exclude
synthetic neighboring content and carry text format/no-store.

The harness uses mock tracker pages and synthetic configuration/accounts. It does
not establish live tracker authentication, mirror compatibility or challenge
solving. All test application data is isolated and removed after execution.
