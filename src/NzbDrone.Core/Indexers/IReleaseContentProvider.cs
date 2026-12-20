using System;
using System.Threading.Tasks;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers
{
    public interface IReleaseContentProvider
    {
        Task<string> GetReleaseContent(ReleaseInfo release, bool includeContent);
    }

    public class ReleaseContentException : Exception
    {
        public int StatusCode { get; }

        public ReleaseContentException(int statusCode, string code)
            : base(code)
        {
            StatusCode = statusCode;
        }
    }
}
