using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests
{
    [TestFixture]
    public class ReleaseContentExtractorFixture : TestBase
    {
        [TestCase("rutor", ReleaseContentProfile.Rutor, "Actual description & details.\n\nSecond paragraph.")]
        [TestCase("rutracker", ReleaseContentProfile.RuTracker, "Original description.\n\nRelease details.")]
        public void should_extract_only_description(string fixture, ReleaseContentProfile profile, string expected)
        {
            ReleaseContentExtractor.Extract(ReadAllText($"Files/Indexers/ReleaseContent/{fixture}.html"), profile).Should().Be(expected);
        }

        [TestCase("<p>First <b>inline</b> text.</p><p>Second paragraph.</p>", "First inline text.\n\nSecond paragraph.")]
        [TestCase("Video:<br>1920x1080<br>Audio: Russian", "Video:\n1920x1080\nAudio: Russian")]
        [TestCase("First paragraph.<br><br>Second paragraph.", "First paragraph.\n\nSecond paragraph.")]
        [TestCase("<table><tr><th>Video:</th><td>1080p</td></tr><tr><td>Audio:</td><td>Russian</td></tr></table>", "Video: 1080p\nAudio: Russian")]
        [TestCase("<pre>Video: 1080p\r\nAudio: Russian\n  Channels: 6</pre>", "Video: 1080p\nAudio: Russian\nChannels: 6")]
        [TestCase("<div>First\n  <span>inline</span>\n  text.</div><div>Second.</div>", "First inline text.\nSecond.")]
        public void should_preserve_reading_boundaries_without_html_indentation(string html, string expected)
        {
            ReleaseContentExtractor.Extract(WrapRutor(html), ReleaseContentProfile.Rutor).Should().Be(expected);
        }

        [Test]
        public void should_handle_deep_nesting_without_recursive_traversal()
        {
            var html = WrapRutor(string.Concat(System.Linq.Enumerable.Repeat("<div>", 2000)) +
                "Visible content" + string.Concat(System.Linq.Enumerable.Repeat("</div>", 2000)));
            ReleaseContentExtractor.Extract(html, ReleaseContentProfile.Rutor).Should().Be("Visible content");
        }

        [TestCase("<table id='details'><tr><td>Label only</td></tr><tr><td>Later</td><td>Wrong fallback</td></tr></table>")]
        [TestCase("<table id='details'><tbody></tbody><tbody><tr><td>Later</td><td>Wrong fallback</td></tr></tbody></table>")]
        public void should_not_skip_malformed_first_row_or_body(string html)
        {
            Action act = () => ReleaseContentExtractor.Extract(html, ReleaseContentProfile.Rutor);
            act.Should().Throw<ReleaseContentException>().Which.StatusCode.Should().Be(422);
        }

        [TestCase(" ")]
        [TestCase("<script>Only hidden content</script>")]
        public void should_reject_empty_description_cell(string content)
        {
            Action act = () => ReleaseContentExtractor.Extract(WrapRutor(content), ReleaseContentProfile.Rutor);
            act.Should().Throw<ReleaseContentException>().Which.StatusCode.Should().Be(422);
        }

        [Test]
        public void should_accept_implicitly_inserted_table_body_without_neighboring_rows()
        {
            var html = "<table id='details'><tr><td>Label</td><td>Only selected description</td><td>Extra cell</td></tr>" +
                "<tr><td>Связанные раздачи</td><td>Other movie 1080p Audio</td></tr></table>";
            ReleaseContentExtractor.Extract(html, ReleaseContentProfile.Rutor).Should().Be("Only selected description");
        }

        [TestCase("<div id='details'> </div>", 422)]
        [TestCase("<div id='details'><script>hidden</script></div>", 422)]
        [TestCase("<div id='details'>one</div><div id='details'>two</div>", 422)]
        [TestCase("<body>Whole page is never a fallback</body>", 422)]
        [TestCase("<div id='description'>Legacy selector is not a fallback</div>", 422)]
        [TestCase("<title>Just a moment...</title><div id='details'>challenge</div>", 502)]
        [TestCase("<div class='error'>Private upstream error</div><div id='details'>invalid</div>", 502)]
        public void should_reject_invalid_pages_with_sanitized_errors(string html, int status)
        {
            Action act = () => ReleaseContentExtractor.Extract(html, ReleaseContentProfile.Rutor);
            act.Should().Throw<ReleaseContentException>().Which.StatusCode.Should().Be(status);
        }

        [Test]
        public void should_reject_login_page()
        {
            Action act = () => ReleaseContentExtractor.Extract(ReadAllText("Files/Indexers/ReleaseContent/login.html"), ReleaseContentProfile.Rutor);
            act.Should().Throw<ReleaseContentException>().WithMessage("upstream_page_rejected");
        }

        [TestCase("<div id='topic_main'><div class='post_body'>No post body group</div></div>", 422)]
        [TestCase("<table id='topic_main'><tbody id='post_1'><tr><td>Missing original description</td></tr></tbody><tbody id='post_2'><tr><td><div class='post_body'>Reply</div></td></tr></tbody></table>", 422)]
        [TestCase("<table id='topic_main'><tbody id='post_1'><tr><td><div class='post_body'>one</div><div class='post_body'>two</div></td></tr></tbody></table>", 422)]
        [TestCase("<table id='topic_main'><tbody id='post_1'><tr><td><div class='post_body'>one</div></td></tr></tbody><tbody id='post_1'><tr><td>duplicate</td></tr></tbody></table>", 422)]
        [TestCase("<table id='topic_main'><tbody id='post_invalid'><tr><td><div class='post_body'>Malformed first post</div></td></tr></tbody><tbody id='post_2'><tr><td><div class='post_body'>Reply</div></td></tr></tbody></table>", 422)]
        [TestCase("<table id='topic_main'><tr id='post_1'><td><div class='post_body'>Wrong element</div></td></tr></table>", 422)]
        [TestCase("<div class='post_body'>No topic container</div>", 502)]
        public void should_require_original_post_structure(string html, int status)
        {
            Action act = () => ReleaseContentExtractor.Extract("<span id='logged-in-username'>User</span>" + html, ReleaseContentProfile.RuTracker);
            act.Should().Throw<ReleaseContentException>().Which.StatusCode.Should().Be(status);
        }

        [Test]
        public void should_require_authenticated_topic_marker()
        {
            var html = ReadAllText("Files/Indexers/ReleaseContent/rutracker.html").Replace("id=\"logged-in-username\"", "id=\"unrelated\"");
            Action act = () => ReleaseContentExtractor.Extract(html, ReleaseContentProfile.RuTracker);
            act.Should().Throw<ReleaseContentException>().WithMessage("invalid_topic_page");
        }

        [TestCase("https://foreign.example/forum/viewtopic.php?t=7")]
        [TestCase("http://tracker.example/forum/viewtopic.php?t=7")]
        [TestCase("https://tracker.example:444/forum/viewtopic.php?t=7")]
        [TestCase("https://user@tracker.example/forum/viewtopic.php?t=7")]
        [TestCase("https://tracker.example/forum/viewtopic.php?t=7#fragment")]
        [TestCase("https://tracker.example/forum/viewtopic.php?t=7&other=1")]
        [TestCase("https://tracker.example/forum/dl.php?t=7")]
        public void should_reject_unsafe_detail_urls(string url)
        {
            Action act = () => ReleaseContentExtractor.ValidateUrl(url, "https://tracker.example/", ReleaseContentProfile.RuTracker);
            act.Should().Throw<ReleaseContentException>().WithMessage("unsafe_detail_url");
        }

        [TestCase("https://tracker.example/torrent/7/release-title/", ReleaseContentProfile.Rutor)]
        [TestCase("https://tracker.example/torrent/7/%D1%82%D0%B5%D1%81%D1%82", ReleaseContentProfile.Rutor)]
        [TestCase("https://tracker.example/forum/viewtopic.php?t=7", ReleaseContentProfile.RuTracker)]
        public void should_accept_only_configured_detail_urls(string url, ReleaseContentProfile profile)
        {
            ReleaseContentExtractor.ValidateUrl(url, "https://tracker.example/", profile).AbsoluteUri.Should().Be(url);
        }

        private static string WrapRutor(string content)
        {
            return "<table id='details'><tbody><tr><td>Excluded label</td><td>" + content + "</td></tr></tbody></table>";
        }
    }
}
