using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Fetch.Sync;
using Xunit;

namespace Fetch.Tests
{
    /// <summary>
    /// Being offline is routine and must stay quiet; a broken configuration must not (audit
    /// findings R5 and R6).
    /// </summary>
    public class SyncFailureClassifierTests
    {
        [Theory]
        [InlineData(SocketError.HostNotFound)]
        [InlineData(SocketError.NetworkUnreachable)]
        [InlineData(SocketError.HostUnreachable)]
        [InlineData(SocketError.NetworkDown)]
        [InlineData(SocketError.ConnectionRefused)]
        [InlineData(SocketError.TimedOut)]
        public void Unreachable_network_errors_are_treated_as_offline(SocketError error)
        {
            var exception = new HttpRequestException("failed", new SocketException((int)error));

            Assert.True(SyncFailureClassifier.IsLikelyOffline(exception));
        }

        [Fact]
        public void A_bare_http_request_exception_is_treated_as_offline()
        {
            Assert.True(SyncFailureClassifier.IsLikelyOffline(new HttpRequestException("name resolution failed")));
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound)]
        [InlineData(HttpStatusCode.Forbidden)]
        [InlineData(HttpStatusCode.ProxyAuthenticationRequired)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public void An_http_error_status_is_not_offline(HttpStatusCode status)
        {
            // The server answered: a wrong tag, an expired share link, or a proxy wanting
            // credentials is a problem the user has to be told about.
            HttpRequestException exception = Assert.Throws<HttpRequestException>(
                () => new HttpResponseMessage(status).EnsureSuccessStatusCode());

            Assert.False(SyncFailureClassifier.IsLikelyOffline(exception));
        }

        [Fact]
        public void A_proxy_that_cannot_reach_the_source_is_still_offline()
        {
            // Shape of a failed CONNECT through a proxy on .NET 10: a status, but no answer from the source.
            var exception = new HttpRequestException(
                HttpRequestError.ProxyTunnelError, "proxy tunnel failed", null, HttpStatusCode.BadGateway);

            Assert.True(SyncFailureClassifier.IsLikelyOffline(exception));
        }

        [Fact]
        public void A_nested_socket_error_is_found_through_inner_exceptions()
        {
            var exception = new InvalidOperationException(
                "outer",
                new HttpRequestException("inner", new SocketException((int)SocketError.HostNotFound)));

            Assert.True(SyncFailureClassifier.IsLikelyOffline(exception));
        }

        [Fact]
        public void A_failed_integrity_check_is_not_offline()
        {
            Assert.False(SyncFailureClassifier.IsLikelyOffline(
                new InvalidDataException("The downloaded packages failed their integrity check.")));
        }

        [Fact]
        public void A_missing_package_folder_is_not_offline()
        {
            Assert.False(SyncFailureClassifier.IsLikelyOffline(
                new DirectoryNotFoundException("Package source folder not found: X")));
        }

        [Fact]
        public void A_stalled_download_is_not_offline()
        {
            Assert.False(SyncFailureClassifier.IsLikelyOffline(
                new TimeoutException("The package download stopped making progress.")));
        }

        [Fact]
        public void A_connection_reset_is_not_treated_as_offline()
        {
            // The host answered, so this is a transfer problem worth telling the user about.
            var exception = new HttpRequestException("reset", new SocketException((int)SocketError.ConnectionReset));

            Assert.False(SyncFailureClassifier.IsLikelyOffline(exception));
        }

        [Fact]
        public void A_null_exception_is_not_offline()
        {
            Assert.False(SyncFailureClassifier.IsLikelyOffline(null));
        }
    }
}
