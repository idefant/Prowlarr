using System;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.IndexerProxies;
using NzbDrone.Core.IndexerProxies.FlareSolverr;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests
{
    [TestFixture]
    public class ReleaseContentFlareSolverrFixture : CoreTest<FlareSolverr>
    {
        private HttpRequest _request;
        private HttpResponse _challenge;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(new CacheManager());
            Subject.Definition = new IndexerProxyDefinition { Settings = new FlareSolverrSettings { Host = "http://solver.example/" } };
            _request = new HttpRequest("https://tracker.example/torrent/123", HttpAccept.Html)
            {
                RequireRedirectSafety = true,
                AllowAutoRedirect = false
            };
            _request.Cookies["session"] = "private-indexer-cookie";
            _request.Headers["Authorization"] = "private-indexer-header";
            _challenge = new HttpResponse(_request, new HttpHeader { { "Server", "cloudflare" }, { "Content-Type", "text/html" } }, new CookieCollection(), "<title>Just a moment...</title>", statusCode: HttpStatusCode.Forbidden);
        }

        private void SolverResponse(string solvedUrl, string cookieDomain = "tracker.example")
        {
            Mocker.GetMock<IHttpClient>().Setup(x => x.Execute(It.Is<HttpRequest>(r => r.Url.Host == "solver.example")))
                .Returns((HttpRequest request) =>
                {
                    request.GetContent().Should().NotContain("private-indexer");
                    request.Cookies.Should().BeEmpty();
                    request.LogResponseContent.Should().BeFalse();
                    request.LogHttpError.Should().BeFalse();
                    request.ContentSummary.Should().BeNull();
                    var json = JsonConvert.SerializeObject(new
                    {
                        solution = new
                        {
                            url = solvedUrl,
                            userAgent = "Synthetic browser",
                            cookies = new[] { new { name = "cf_clearance", value = "synthetic", domain = cookieDomain, path = "/", secure = true } }
                        }
                    });
                    return new HttpResponse(request, new HttpHeader { { "Content-Type", "application/json" } }, new CookieCollection(), json);
                });
        }

        [Test]
        public void should_solve_get_without_indexer_auth_then_retry_original_url()
        {
            SolverResponse(_request.Url.FullUri);
            var final = new HttpResponse(_request, new HttpHeader(), new CookieCollection(), "Synthetic response");
            Mocker.GetMock<IHttpClient>().Setup(x => x.Execute(_request)).Returns(final);
            Subject.PostResponse(_challenge).Should().BeSameAs(final);
            _request.Cookies["session"].Should().Be("private-indexer-cookie");
            _request.Cookies["cf_clearance"].Should().Be("synthetic");
            _request.AllowAutoRedirect.Should().BeFalse();
            Mocker.GetMock<IHttpClient>().Verify(x => x.Execute(_request), Times.Once());
        }

        [TestCase("https://foreign.example/torrent/123", "tracker.example")]
        [TestCase("https://tracker.example/torrent/456", "tracker.example")]
        [TestCase("https://tracker.example/torrent/123", "foreign.example")]
        public void should_reject_unsafe_solution_before_authenticated_retry(string url, string domain)
        {
            SolverResponse(url, domain);
            Action act = () => Subject.PostResponse(_challenge);
            act.Should().Throw<FlareSolverrException>();
            _request.Cookies.Should().NotContainKey("cf_clearance");
            Mocker.GetMock<IHttpClient>().Verify(x => x.Execute(_request), Times.Never());
        }

        [Test]
        public void should_never_send_authentication_post_to_solver()
        {
            _request.Method = HttpMethod.Post;
            _request.SetContent("private-indexer-password");
            Subject.PostResponse(_challenge).Should().BeSameAs(_challenge);
            Mocker.GetMock<IHttpClient>().Verify(x => x.Execute(It.IsAny<HttpRequest>()), Times.Never());
        }

        [Test]
        public void should_not_include_mislabeled_upstream_error_body_in_trace_string()
        {
            var response = new HttpResponse(_request, new HttpHeader { { "Content-Type", "text/plain" } }, new CookieCollection(), "<html>Private upstream body</html>", statusCode: HttpStatusCode.InternalServerError);
            response.ToString().Should().NotContain("Private upstream body");
        }
    }
}
