using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Definitions;
using NzbDrone.Core.Indexers.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests
{
    [TestFixture]
    public class ReleaseContentProviderFixture : CoreTest<RuTracker>
    {
        private ReleaseInfo _release;

        [SetUp]
        public void Setup()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Subject.Definition = new IndexerDefinition
            {
                Id = 7,
                Name = "Synthetic tracker",
                Settings = new RuTrackerSettings { BaseUrl = "https://tracker.example/", Username = "synthetic", Password = "synthetic" }
            };
            _release = new ReleaseInfo { IndexerId = 7, InfoUrl = "https://tracker.example/forum/viewtopic.php?t=123" };
            Mocker.GetMock<IIndexerStatusService>().Setup(x => x.GetBlockedProviders()).Returns(new List<IndexerStatus>());
            Mocker.GetMock<IIndexerStatusService>().Setup(x => x.GetIndexerCookies(7)).Returns(new Dictionary<string, string> { { "session", "old" } });
            Mocker.GetMock<IIndexerStatusService>().Setup(x => x.GetIndexerCookiesExpirationDate(7)).Returns(DateTime.Now.AddDays(1));
            Mocker.GetMock<IConfigService>().SetupGet(x => x.LogIndexerResponse).Returns(true);
        }

        private HttpResponse Page(HttpRequest request, string html, HttpStatusCode status = HttpStatusCode.OK, string location = null)
        {
            var headers = new HttpHeader { { "Content-Type", "text/html; charset=utf-8" } };
            if (location != null)
            {
                headers.Add("Location", location);
            }

            return new HttpResponse(request, headers, new CookieCollection(), html, statusCode: status);
        }

        [Test]
        public async Task should_require_opt_in_before_any_request()
        {
            _release.InfoUrl = "invalid URL must not be validated without opt-in";
            Func<Task> act = () => Subject.GetReleaseContent(_release, false);
            (await act.Should().ThrowAsync<ReleaseContentException>()).Which.StatusCode.Should().Be(400);
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), It.IsAny<IndexerDefinition>()), Times.Never());
        }

        [TestCase("https://foreign.example/forum/viewtopic.php?t=123")]
        [TestCase("https://tracker.example/forum/login.php")]
        [TestCase("https://tracker.example/torrent/123")]
        [TestCase("https://tracker.example/forum/viewtopic.php?t=123&extra=1")]
        public async Task should_reject_unsafe_saved_url_without_sending_cookies(string detailsUrl)
        {
            _release = new ReleaseInfo { IndexerId = 7, InfoUrl = detailsUrl };
            Func<Task> act = () => Subject.GetReleaseContent(_release, true);
            (await act.Should().ThrowAsync<ReleaseContentException>()).Which.StatusCode.Should().Be(422);
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), It.IsAny<IndexerDefinition>()), Times.Never());
        }

        [TestCase("https://foreign.example/forum/viewtopic.php?t=123")]
        [TestCase("https://tracker.example/forum/login.php")]
        public async Task should_not_follow_redirect_or_send_cookies_to_target(string target)
        {
            Mocker.GetMock<IIndexerHttpClient>().Setup(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), Subject.Definition))
                .ReturnsAsync((HttpRequest request, IndexerDefinition _) =>
                {
                    request.AllowAutoRedirect.Should().BeFalse();
                    request.LogResponseContent.Should().BeFalse();
                    request.LogHttpError.Should().BeFalse();
                    request.Url.FullUri.Should().Be(_release.InfoUrl);
                    return Page(request, "Private redirect body", HttpStatusCode.Found, target);
                });
            Func<Task> act = () => Subject.GetReleaseContent(_release, true);
            await act.Should().ThrowAsync<ReleaseContentException>().WithMessage("upstream_response_rejected");
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), Subject.Definition), Times.Once());
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task should_refresh_auth_once_and_validate_retried_page(bool persistentLogin)
        {
            var detailCalls = 0;
            Mocker.GetMock<IIndexerHttpClient>().Setup(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), Subject.Definition))
                .ReturnsAsync((HttpRequest request, IndexerDefinition _) =>
                {
                    request.AllowAutoRedirect.Should().BeFalse();
                    request.LogResponseContent.Should().BeFalse();
                    request.RequireRedirectSafety.Should().BeTrue();
                    request.Encoding.CodePage.Should().Be(1251);
                    if (request.Method == HttpMethod.Post)
                    {
                        request.Url.FullUri.Should().Be("https://tracker.example/forum/login.php");
                        request.ContentSummary.Should().BeNull();
                        var auth = Page(request, "<span id=\"logged-in-username\">Synthetic user</span>");
                        auth.Cookies.Add(new Cookie("session", "fresh"));
                        return auth;
                    }

                    detailCalls++;
                    if (detailCalls == 1 || persistentLogin)
                    {
                        return Page(request, ReadAllText("Files/Indexers/ReleaseContent/login.html"));
                    }

                    request.Cookies["session"].Should().Be("fresh");
                    return Page(request, ReadAllText("Files/Indexers/ReleaseContent/rutracker.html"));
                });

            if (persistentLogin)
            {
                Func<Task> act = () => Subject.GetReleaseContent(_release, true);
                await act.Should().ThrowAsync<ReleaseContentException>().WithMessage("authentication_failed");
            }
            else
            {
                (await Subject.GetReleaseContent(_release, true)).Should().Be("Original description.\n\nRelease details.");
            }

            detailCalls.Should().Be(2);
            Mocker.GetMock<IEventAggregator>().Verify(x => x.PublishEvent(It.IsAny<IndexerQueryEvent>()), Times.Exactly(2));
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.Is<HttpRequest>(r => r.Method == HttpMethod.Post), Subject.Definition), Times.Once());
        }

        [Test]
        public async Task should_respect_blocked_indexer_before_fetch()
        {
            Mocker.GetMock<IIndexerStatusService>().Setup(x => x.GetBlockedProviders()).Returns(new List<IndexerStatus> { new IndexerStatus { ProviderId = 7 } });
            Func<Task> act = () => Subject.GetReleaseContent(_release, true);
            (await act.Should().ThrowAsync<ReleaseContentException>()).Which.StatusCode.Should().Be(429);
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), It.IsAny<IndexerDefinition>()), Times.Never());
        }

        [Test]
        public async Task should_not_parse_error_response_or_expose_body()
        {
            Mocker.GetMock<IIndexerHttpClient>().Setup(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), Subject.Definition))
                .ReturnsAsync((HttpRequest request, IndexerDefinition _) => Page(request, "<div>Private upstream body</div>", HttpStatusCode.InternalServerError));
            Func<Task> act = () => Subject.GetReleaseContent(_release, true);
            await act.Should().ThrowAsync<ReleaseContentException>().WithMessage("upstream_response_rejected");
        }
    }
}
