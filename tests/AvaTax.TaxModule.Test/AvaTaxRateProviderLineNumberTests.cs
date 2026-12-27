using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Avalara.AvaTax.RestClient;
using AvaTax.TaxModule.Core;
using AvaTax.TaxModule.Data.Providers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.TaxModule.Core.Model;
using Xunit;

namespace AvaTax.TaxModule.Test
{
    [Trait("Category", "CI")]
    public class AvaTaxRateProviderLineNumberTests
    {
        [Fact]
        public void CalculateRates_LinesWithSameId_EachLineGetsItsOwnTax()
        {
            // A product and its tier prices are evaluated as lines with the same id
            var lines = new[]
            {
                new TaxLine { Id = "product", Quantity = 0, Amount = 100m },
                new TaxLine { Id = "product", Quantity = 5, Amount = 90m },
                new TaxLine { Id = "product", Quantity = 10, Amount = 80m },
            };

            var (rates, sentNumbers) = Calculate(lines);

            Assert.Equal(3, sentNumbers.Distinct().Count());
            Assert.Equal(3, rates.Count);
            Assert.Equal(10m, rates.Single(x => ReferenceEquals(x.Line, lines[0])).Rate);
            Assert.Equal(9m, rates.Single(x => ReferenceEquals(x.Line, lines[1])).Rate);
            Assert.Equal(8m, rates.Single(x => ReferenceEquals(x.Line, lines[2])).Rate);
        }

        [Fact]
        public void CalculateRates_GeneratedNumberEqualsAnotherId_NumbersStayUnique()
        {
            var lines = new[]
            {
                new TaxLine { Id = "product", Amount = 100m },
                new TaxLine { Id = "product", Amount = 90m },
                new TaxLine { Id = "product#2", Amount = 80m },
            };

            var (rates, sentNumbers) = Calculate(lines);

            Assert.Equal(3, sentNumbers.Distinct().Count());
            Assert.Equal("product#2", sentNumbers[2]);
            Assert.Equal([10m, 9m, 8m], lines.Select(line => rates.Single(x => ReferenceEquals(x.Line, line)).Rate));
        }

        [Fact]
        public void CalculateRates_LinesWithUniqueIds_IdsAreSentAsLineNumbers()
        {
            var lines = new[]
            {
                new TaxLine { Id = "line1", Amount = 100m },
                new TaxLine { Amount = 50m },
                new TaxLine { Id = "line2", Amount = 90m },
            };

            var (rates, sentNumbers) = Calculate(lines);

            Assert.Equal(["line1", "line2"], sentNumbers);
            Assert.Equal([lines[0], lines[2]], rates.Select(x => x.Line));
        }

        private static (List<TaxRate> Rates, List<string> SentNumbers) Calculate(TaxLine[] lines)
        {
            using var avalara = new FakeAvalara();

            var provider = new AvaTaxRateProvider(
                Mock.Of<ILogger<AvaTaxRateProvider>>(),
                settings => new AvaTaxClient("test", "1.0", "test", avalara.Url).WithSecurity(settings.AccountNumber, settings.LicenseKey),
                Options.Create(new AvaTaxSecureOptions { AccountNumber = "account", LicenseKey = "key" }))
            {
                Settings =
                [
                    new ObjectSettingEntry(ModuleConstants.Settings.Credentials.ServiceUrl) { Value = "https://sandbox-rest.avatax.com" },
                    new ObjectSettingEntry(ModuleConstants.Settings.Credentials.CompanyCode) { Value = "DEFAULT" },
                ],
            };

            var context = new TaxEvaluationContext
            {
                Id = "cart",
                Currency = "USD",
                Customer = new Customer { Id = "customer" },
                Address = new Address { Line1 = "1 Test St", City = "Irvine", RegionName = "CA", PostalCode = "92614", CountryCode = "US", CountryName = "US" },
                Lines = lines,
            };

            var rates = provider.CalculateRates(context).ToList();

            return (rates, avalara.SentNumbers);
        }

        /// <summary>
        /// Local stand-in for the Avalara service: taxes every line at 10% and echoes its line number.
        /// </summary>
        private sealed class FakeAvalara : IDisposable
        {
            private readonly HttpListener _listener = new();

            public Uri Url { get; }
            public List<string> SentNumbers { get; } = [];

            public FakeAvalara()
            {
                using (var socket = new TcpListener(IPAddress.Loopback, 0))
                {
                    socket.Start();
                    Url = new Uri($"http://localhost:{((IPEndPoint)socket.LocalEndpoint).Port}/");
                }

                _listener.Prefixes.Add(Url.ToString());
                _listener.Start();
                _ = Task.Run(HandleRequestAsync);
            }

            public void Dispose() => _listener.Close();

            private async Task HandleRequestAsync()
            {
                var httpContext = await _listener.GetContextAsync();

                await using var body = httpContext.Request.Headers["Content-Encoding"] == "gzip"
                    ? new GZipStream(httpContext.Request.InputStream, CompressionMode.Decompress)
                    : (Stream)httpContext.Request.InputStream;
                using var request = await JsonDocument.ParseAsync(body);

                var lines = request.RootElement.GetProperty("lines").EnumerateArray()
                    .Select(x => new { lineNumber = x.GetProperty("number").GetString(), tax = x.GetProperty("amount").GetDecimal() * 0.1m })
                    .ToList();
                SentNumbers.AddRange(lines.Select(x => x.lineNumber));

                httpContext.Response.StatusCode = (int)HttpStatusCode.Created;
                httpContext.Response.ContentType = "application/json";
                await httpContext.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { lines })));
                httpContext.Response.Close();
            }
        }
    }
}
