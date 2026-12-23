using System.Net;
using System.Net.Http;

namespace VR.WolverineTool.Tests.Fakes
{
    /// <summary>The internet for tests: one answer for every request, or no connection at all.</summary>
    internal sealed class AnswerHandler : HttpMessageHandler
    {
        private readonly byte[]? answer;

        public AnswerHandler(byte[]? answer)
        {
            this.answer = answer;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (this.answer is null)
                throw new HttpRequestException("No connection");

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(this.answer) });
        }
    }
}
