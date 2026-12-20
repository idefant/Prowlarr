using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace NzbDrone.Core.Indexers
{
    public enum ReleaseContentProfile
    {
        Rutor,
        RuTracker
    }

    public static class ReleaseContentExtractor
    {
        public static Uri ValidateUrl(string url, string configuredUrl, ReleaseContentProfile profile)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                !Uri.TryCreate(configuredUrl, UriKind.Absolute, out var origin) ||
                (uri.Scheme != "https" && uri.Scheme != "http") ||
                uri.Scheme != origin.Scheme || uri.IdnHost != origin.IdnHost || uri.Port != origin.Port ||
                uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 ||
                !(profile == ReleaseContentProfile.Rutor
                    ? Regex.IsMatch(uri.PathAndQuery, @"^/torrent/[1-9][0-9]*(?:/[^/?#]+)?/?$")
                    : Regex.IsMatch(uri.PathAndQuery, @"^/forum/viewtopic\.php\?t=[1-9][0-9]*$")))
            {
                throw new ReleaseContentException(422, "unsafe_detail_url");
            }

            return uri;
        }

        public static string Extract(string html, ReleaseContentProfile profile)
        {
            if (string.IsNullOrEmpty(html) || html.Length > 2 * 1024 * 1024)
            {
                throw new ReleaseContentException(502, "invalid_content_size");
            }

            using var document = new HtmlParser().ParseDocument(html);
            if (document.QuerySelector("input[type=password], form[action*='login'], #login-form, #cf-challenge-running, #challenge-form, .cf-challenge, .g-recaptcha, .msg-main, .error, #error, .error-message") != null ||
                Regex.IsMatch(document.Title ?? "", @"(?i)login|sign in|captcha|just a moment|access denied|error|ошибка|вход"))
            {
                throw new ReleaseContentException(502, "upstream_page_rejected");
            }

            var matches = document.QuerySelectorAll("#details").ToArray();
            if (profile == ReleaseContentProfile.Rutor)
            {
                var table = matches.Length == 1 && matches[0].LocalName == "table" ? matches[0] : null;
                var body = table?.Children.FirstOrDefault(element => element.LocalName == "tbody");
                var firstRow = body?.Children.FirstOrDefault(element => element.LocalName == "tr");
                matches = firstRow?.Children.Where(element => element.LocalName == "td").Skip(1).Take(1).ToArray()
                    ?? Array.Empty<IElement>();
            }

            if (profile == ReleaseContentProfile.RuTracker)
            {
                var topics = document.QuerySelectorAll("#topic_main");
                if (topics.Length != 1 || document.QuerySelectorAll("#logged-in-username").Length != 1)
                {
                    throw new ReleaseContentException(502, "invalid_topic_page");
                }

                var firstPost = topics[0].QuerySelector("tbody[id^='post_']");
                if (firstPost == null || !Regex.IsMatch(firstPost.Id, @"^post_[1-9][0-9]*$") ||
                    topics[0].QuerySelectorAll("tbody[id='" + firstPost.Id + "']").Length != 1)
                {
                    throw new ReleaseContentException(422, "missing_original_post");
                }

                matches = firstPost.QuerySelectorAll(".post_body").ToArray();
            }

            if (matches.Length != 1)
            {
                throw new ReleaseContentException(422, "ambiguous_or_missing_description");
            }

            return CleanDescription(matches[0]);
        }

        private static string CleanDescription(IElement block)
        {
            foreach (var element in block.QuerySelectorAll("script, style, form, input, button, iframe, object, embed, video, audio, nav, noscript, #comments, #comment, .comments, .download, .download-widget, .attach, .attachment, .magnet-link, a[href^='magnet:'], a[href*='.torrent'], a[href*='dl.php'], a[href*='/download/']").ToArray())
            {
                element.Remove();
            }

            var buffer = new StringBuilder();
            var pending = new Stack<(INode Node, bool Closing, bool Preformatted)>();
            pending.Push((block, false, false));
            while (pending.TryPop(out var entry))
            {
                if (entry.Node is IText textNode)
                {
                    var value = textNode.TextContent.Replace("\r\n", "\n").Replace('\r', '\n');
                    buffer.Append(Regex.Replace(value, entry.Preformatted ? @"[^\S\n]+" : @"\s+", " "));
                    continue;
                }

                if (entry.Node is not IElement element)
                {
                    continue;
                }

                var tag = element.LocalName;
                if (tag == "br")
                {
                    buffer.Append('\n');
                    continue;
                }

                var boundary = tag switch
                {
                    "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "blockquote" => 2,
                    "div" or "li" or "tr" or "pre" or "table" or "ul" or "ol" or "dl" or "dt" or "dd" or "section" or "article" => 1,
                    _ => 0
                };
                AppendBoundary(buffer, boundary);
                if (entry.Closing)
                {
                    if (tag is "td" or "th")
                    {
                        buffer.Append(' ');
                    }

                    continue;
                }

                pending.Push((element, true, entry.Preformatted));
                foreach (var child in element.ChildNodes.Reverse())
                {
                    pending.Push((child, false, entry.Preformatted || tag == "pre"));
                }
            }

            var text = Regex.Replace(buffer.ToString(), @"[^\S\n]+", " ");
            text = Regex.Replace(text, @" *\n *", "\n").Trim();
            if (text.Length == 0)
            {
                throw new ReleaseContentException(422, "empty_description");
            }

            if (text.Length > 200000)
            {
                throw new ReleaseContentException(502, "content_too_large");
            }

            return text;
        }

        private static void AppendBoundary(StringBuilder buffer, int lines)
        {
            if (lines == 0)
            {
                return;
            }

            while (buffer.Length > 0 && buffer[buffer.Length - 1] is ' ' or '\t')
            {
                buffer.Length--;
            }

            if (buffer.Length == 0)
            {
                return;
            }

            var existing = 0;
            for (var index = buffer.Length - 1; index >= 0 && buffer[index] == '\n'; index--)
            {
                existing++;
            }

            if (existing < lines)
            {
                buffer.Append('\n', lines - existing);
            }
        }
    }
}
