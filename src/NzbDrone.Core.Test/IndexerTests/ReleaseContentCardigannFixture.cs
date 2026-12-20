using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Definitions.Cardigann;
using NzbDrone.Core.IndexerVersions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests
{
    [TestFixture]
    public class ReleaseContentCardigannFixture : CoreTest<Cardigann>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(new CacheManager());
            Subject.Definition = new IndexerDefinition
            {
                Id = 7,
                Settings = new CardigannSettings
                {
                    BaseUrl = "https://tracker.example/",
                    DefinitionFile = "rutor",
                    ExtraFieldData = new Dictionary<string, object> { { "cookie", "session=synthetic" } }
                }
            };
            Mocker.GetMock<IIndexerStatusService>().Setup(x => x.GetBlockedProviders()).Returns(new List<IndexerStatus>());
            Mocker.GetMock<IIndexerDefinitionUpdateService>().Setup(x => x.GetCachedDefinition("rutor")).Returns(new CardigannDefinition
            {
                Id = "rutor",
                Encoding = "UTF-8",
                Links = new List<string> { "https://tracker.example/" },
                Caps = new CapabilitiesBlock(),
                Settings = new List<SettingsField>(),
                Search = new SearchBlock
                {
                    Headers = new Dictionary<string, List<string>> { { "X-Synthetic-Header", new List<string> { "retained" } } }
                }
            });
        }

        [Test]
        public async Task should_reuse_rutor_headers_encoding_and_configured_cookies()
        {
            Mocker.GetMock<IIndexerHttpClient>().Setup(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), Subject.Definition))
                .ReturnsAsync((HttpRequest request, IndexerDefinition _) =>
                {
                    request.Headers["X-Synthetic-Header"].Should().Be("retained");
                    request.Encoding.WebName.Should().Be("utf-8");
                    request.Cookies["session"].Should().Be("synthetic");
                    request.AllowAutoRedirect.Should().BeFalse();
                    return new HttpResponse(request, new HttpHeader { { "Content-Type", "text/html" } }, new CookieCollection(), ReadAllText("Files/Indexers/ReleaseContent/rutor.html"));
                });
            var release = new ReleaseInfo { InfoUrl = "https://tracker.example/torrent/123/release" };
            (await Subject.GetReleaseContent(release, true)).Should().Be("Actual description & details.\n\nSecond paragraph.");
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), Subject.Definition), Times.Once());
        }

        [TestCase("https://foreign.example/torrent/123")]
        [TestCase("https://tracker.example/search/123")]
        [TestCase("https://tracker.example/forum/viewtopic.php?t=123")]
        [TestCase("https://tracker.example/torrent/123?extra=1")]
        public async Task should_reject_unsafe_saved_url_before_transport(string detailsUrl)
        {
            Func<Task> act = () => Subject.GetReleaseContent(new ReleaseInfo { IndexerId = 7, InfoUrl = detailsUrl }, true);
            (await act.Should().ThrowAsync<ReleaseContentException>()).Which.StatusCode.Should().Be(422);
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), It.IsAny<IndexerDefinition>()), Times.Never());
        }

        [TestCase("rutor", false, 400)]
        [TestCase("other", false, 400)]
        [TestCase("other", true, 501)]
        [TestCase("Rutor", true, 501)]
        public async Task should_require_explicit_opt_in_and_exact_definition_identity(string identity, bool optIn, int status)
        {
            ((CardigannSettings)Subject.Definition.Settings).DefinitionFile = identity;
            Func<Task> act = () => Subject.GetReleaseContent(new ReleaseInfo(), optIn);
            (await act.Should().ThrowAsync<ReleaseContentException>()).Which.StatusCode.Should().Be(status);
            Mocker.GetMock<IIndexerHttpClient>().Verify(x => x.ExecuteProxiedAsync(It.IsAny<HttpRequest>(), It.IsAny<IndexerDefinition>()), Times.Never());
        }
    }
}
