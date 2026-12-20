# Release content patch

`docs/RELEASE-CONTENT.md` is normative for the optional release-content endpoint.
Keep ordinary search and download behavior unchanged. Content requests must require
explicit opt-in, resolve either a cached release or an explicitly saved detail URL, validate the configured origin and
fixed detail path before transport, and extract only the supported description
subtree. Never fall back to whole-page text or expose upstream HTML in errors or
logs. Tests use synthetic pages; live selector compatibility requires separate
validation. The bounded saved `detailsUrl` contract is defined in docs/RELEASE-CONTENT.md;
do not add arbitrary fetch, selector, cookie or header API parameters.

Before declaring a parser complete, follow the content-boundary completion gate
in docs/RELEASE-CONTENT.md: compare actual descriptions and excluded neighboring
content on real pages. Transport/keyword-only success is not parser validation.
