using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Download;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Test.Common;
using Prowlarr.Api.V1.Search;

namespace NzbDrone.Api.Test.Search
{
    [TestFixture]
    public class ReleaseContentControllerFixture : TestBase
    {
        private SearchController _controller;
        private ICached<ReleaseInfo> _cache;
        private Mock<IReleaseContentProvider> _provider;
        private IndexerDefinition _definition;
        private ReleaseInfo _release;

        [SetUp]
        public void Setup()
        {
            var manager = new CacheManager();
            _cache = manager.GetCache<ReleaseInfo>(typeof(SearchController), "remoteReleases");
            _controller = new SearchController(
                Mocker.GetMock<IReleaseSearchService>().Object,
                Mocker.GetMock<IDownloadService>().Object,
                Mocker.GetMock<IIndexerFactory>().Object,
                Mocker.GetMock<IDownloadMappingService>().Object,
                manager,
                TestLogger,
                Mocker.GetMock<IIndexerLimitService>().Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            _controller.HttpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
            _controller.Request.Scheme = "http";
            _controller.Request.Host = new HostString("localhost", 9696);
            _definition = new IndexerDefinition { Id = 7 };
            _release = new ReleaseInfo { IndexerId = 7, Guid = "exact/guid?value=1", Title = "Synthetic release", InfoUrl = "https://tracker.example/torrent/123" };
            _cache.Set("7_" + _release.Guid, _release, TimeSpan.FromMinutes(30));
            var indexer = new Mock<IIndexer>();
            _provider = indexer.As<IReleaseContentProvider>();
            _provider.Setup(x => x.GetReleaseContent(_release, true)).ReturnsAsync("Actual description");
            Mocker.GetMock<IIndexerFactory>().Setup(x => x.All()).Returns(new List<IndexerDefinition> { _definition });
            Mocker.GetMock<IIndexerFactory>().Setup(x => x.GetInstance(_definition)).Returns(indexer.Object);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("false")]
        [TestCase("1")]
        [TestCase("invalid")]
        public async Task should_reject_without_explicit_true_before_provider_or_cache_lookup(string optIn)
        {
            _cache.Clear();
            var result = await _controller.GetContent(7, _release.Guid, optIn);
            result.Result.Should().BeOfType<BadRequestObjectResult>();
            _provider.Verify(x => x.GetReleaseContent(It.IsAny<ReleaseInfo>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<IIndexerFactory>().Verify(x => x.All(), Times.Never());
        }

        [Test]
        public async Task should_fetch_only_exact_cached_reference_without_content_caching()
        {
            for (var i = 0; i < 2; i++)
            {
                var result = await _controller.GetContent(7, _release.Guid, "true");
                var resource = result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ReleaseContentResource>().Which;
                resource.Content.Should().Be("Actual description");
                resource.Format.Should().Be("text");
            }

            _provider.Verify(x => x.GetReleaseContent(_release, true), Times.Exactly(2));
            _controller.Response.Headers.CacheControl.ToString().Should().Be("no-store");
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task should_return_404_for_missing_or_expired_reference(bool expired)
        {
            _cache.Clear();
            if (expired)
            {
                _cache.Set("7_" + _release.Guid, _release, TimeSpan.FromSeconds(-1));
            }

            (await _controller.GetContent(7, _release.Guid, "true")).Result.Should().BeOfType<NotFoundObjectResult>();
            _provider.Verify(x => x.GetReleaseContent(It.IsAny<ReleaseInfo>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public async Task should_reject_unsupported_provider()
        {
            Mocker.GetMock<IIndexerFactory>().Setup(x => x.GetInstance(_definition)).Returns(Mock.Of<IIndexer>());
            var result = await _controller.GetContent(7, _release.Guid, "true");
            result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(501);
        }

        [Test]
        public async Task should_respect_query_limit_before_fetch()
        {
            Mocker.GetMock<IIndexerLimitService>().Setup(x => x.AtQueryLimit(_definition)).Returns(true);
            var result = await _controller.GetContent(7, _release.Guid, "true");
            result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(429);
            _provider.Verify(x => x.GetReleaseContent(It.IsAny<ReleaseInfo>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public async Task should_sanitize_unexpected_provider_error()
        {
            _provider.Setup(x => x.GetReleaseContent(_release, true)).ThrowsAsync(new Exception("<html>private upstream body</html>"));
            var result = await _controller.GetContent(7, _release.Guid, "true");
            var error = result.Result.Should().BeOfType<ObjectResult>().Which;
            error.StatusCode.Should().Be(502);
            error.Value.ToString().Should().Contain("content_fetch_failed").And.NotContain("private upstream body");
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task should_fetch_saved_url_without_search_cache_even_with_fresh_controller(bool restart)
        {
            _cache.Clear();
            if (restart)
            {
                _controller = new SearchController(
                    Mocker.GetMock<IReleaseSearchService>().Object,
                    Mocker.GetMock<IDownloadService>().Object,
                    Mocker.GetMock<IIndexerFactory>().Object,
                    Mocker.GetMock<IDownloadMappingService>().Object,
                    new CacheManager(),
                    TestLogger,
                    Mocker.GetMock<IIndexerLimitService>().Object)
                {
                    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
                };
            }

            _provider.Setup(x => x.GetReleaseContent(It.Is<ReleaseInfo>(r => r.IndexerId == 7 && r.InfoUrl == _release.InfoUrl && r.Guid == null), true))
                .ReturnsAsync("Actual description");
            for (var i = 0; i < 2; i++)
            {
                var result = await _controller.GetContent(7, null, "true", _release.InfoUrl);
                result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ReleaseContentResource>()
                    .Which.Content.Should().Be("Actual description");
            }

            _provider.Verify(x => x.GetReleaseContent(It.Is<ReleaseInfo>(r => r.InfoUrl == _release.InfoUrl), true), Times.Exactly(2));
            Mocker.GetMock<IReleaseSearchService>().Verify(x => x.Search(It.IsAny<NewznabRequest>(), It.IsAny<List<int>>(), It.IsAny<bool>()), Times.Never());
            _cache.Find("7_" + _release.Guid).Should().BeNull();
            _controller.Response.Headers.CacheControl.ToString().Should().Be("no-store");
        }

        [TestCase(null, null)]
        [TestCase(null, "")]
        [TestCase(null, " ")]
        [TestCase("exact-guid", "https://tracker.example/torrent/123")]
        [TestCase("", "https://tracker.example/torrent/123")]
        [TestCase("exact-guid", "")]
        public async Task should_reject_missing_blank_or_mixed_references(string guid, string detailsUrl)
        {
            (await _controller.GetContent(7, guid, "true", detailsUrl)).Result.Should().BeOfType<BadRequestObjectResult>();
            Mocker.GetMock<IIndexerFactory>().Verify(x => x.All(), Times.Never());
            _provider.Verify(x => x.GetReleaseContent(It.IsAny<ReleaseInfo>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public async Task should_reject_mixed_query_keys_even_when_model_binding_converts_blank_guid_to_null()
        {
            _controller.Request.QueryString = new QueryString("?guid=&detailsUrl=https%3A%2F%2Ftracker.example%2Ftorrent%2F123");
            (await _controller.GetContent(7, null, "true", _release.InfoUrl)).Result.Should().BeOfType<BadRequestObjectResult>();
            Mocker.GetMock<IIndexerFactory>().Verify(x => x.All(), Times.Never());
        }

        [TestCase(null)]
        [TestCase("false")]
        [TestCase("1")]
        public async Task should_require_opt_in_for_saved_url(string optIn)
        {
            (await _controller.GetContent(7, null, optIn, _release.InfoUrl)).Result.Should().BeOfType<BadRequestObjectResult>();
            Mocker.GetMock<IIndexerFactory>().Verify(x => x.All(), Times.Never());
        }

        [Test]
        public async Task should_reject_removed_saved_url_indexer()
        {
            Mocker.GetMock<IIndexerFactory>().Setup(x => x.All()).Returns(new List<IndexerDefinition>());
            (await _controller.GetContent(7, null, "true", _release.InfoUrl)).Result.Should().BeOfType<NotFoundObjectResult>();
            _provider.Verify(x => x.GetReleaseContent(It.IsAny<ReleaseInfo>(), It.IsAny<bool>()), Times.Never());
        }

        [TestCase(null)]
        [TestCase("false")]
        [TestCase("true")]
        public async Task ordinary_search_must_not_fetch_any_detail_pages(string optIn)
        {
            _controller.Request.QueryString = new QueryString("?includeContent=" + optIn);
            var releases = Enumerable.Range(1, 1000).Select(i => new ReleaseInfo
            {
                Guid = "release-" + i,
                Title = "Synthetic release " + i,
                IndexerId = 7,
                Description = "Existing description",
                InfoUrl = "https://tracker.example/torrent/" + i
            }).ToList();
            Mocker.GetMock<IReleaseSearchService>().Setup(x => x.Search(It.IsAny<NewznabRequest>(), It.IsAny<List<int>>(), true))
                .ReturnsAsync(new NewznabResults { Releases = releases });

            var result = await _controller.GetAll(new SearchResource { Query = "synthetic", IndexerIds = new List<int> { 7 } });
            result.Should().HaveCount(1000);
            releases.Should().OnlyContain(x => x.Description == "Existing description");
            _cache.Find("7_release-1000").Should().BeSameAs(releases[999]);
            _provider.Verify(x => x.GetReleaseContent(It.IsAny<ReleaseInfo>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<IIndexerFactory>().Verify(x => x.GetInstance(It.IsAny<IndexerDefinition>()), Times.Never());
        }
    }
}
