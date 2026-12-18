using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalara.AvaTax.RestClient;
using AvaTax.TaxModule.Core;
using AvaTax.TaxModule.Core.Services;
using AvaTax.TaxModule.Web.Controller;
using AvaTax.TaxModule.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.Platform.Core.PushNotifications;
using VirtoCommerce.Platform.Core.Security;
using Xunit;

namespace AvaTax.TaxModule.Test
{
    public class AvaTaxServiceUrlTests
    {
        [Theory]
        [InlineData("https://rest.avatax.com")]
        [InlineData("https://rest.avatax.com/")]
        [InlineData("https://sandbox-rest.avatax.com")]
        [InlineData("HTTPS://SANDBOX-REST.AVATAX.COM/")]
        public void IsAllowed_AvalaraHost_True(string serviceUrl)
        {
            Assert.True(AvaTaxServiceUrl.IsAllowed(serviceUrl, null));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("rest.avatax.com")]
        [InlineData("http://rest.avatax.com")]
        [InlineData("https://example.com")]
        [InlineData("https://rest.avatax.com.example.com")]
        [InlineData("https://rest.avatax.com@example.com")]
        [InlineData("https://evilrest.avatax.com")]
        [InlineData("ftp://rest.avatax.com")]
        public void IsAllowed_OtherUrl_False(string serviceUrl)
        {
            Assert.False(AvaTaxServiceUrl.IsAllowed(serviceUrl, null));
        }

        [Fact]
        public void IsAllowed_ConfiguredHost_True()
        {
            var options = new AvaTaxSecureOptions { AllowedServiceHosts = ["avatax-proxy.example.com"] };

            Assert.True(AvaTaxServiceUrl.IsAllowed("https://avatax-proxy.example.com", options));
            Assert.True(AvaTaxServiceUrl.IsAllowed("https://rest.avatax.com", options));
            Assert.False(AvaTaxServiceUrl.IsAllowed("http://avatax-proxy.example.com", options));
            Assert.False(AvaTaxServiceUrl.IsAllowed("https://other.example.com", options));
        }

        [Fact]
        public void TestConnection_RequiresTaxManagePermission()
        {
            var method = typeof(AvaTaxController).GetMethod(nameof(AvaTaxController.TestConnection));
            var attribute = method!.GetCustomAttributes<AuthorizeAttribute>().SingleOrDefault();

            Assert.NotNull(attribute);
            Assert.Equal(ModuleConstants.Security.Permissions.TaxManage, attribute.Policy);
        }

        [Fact]
        public async Task TestConnection_NotAllowedServiceUrl_BadRequestWithoutClientCall()
        {
            var factoryCalled = false;
            var controller = CreateController(_ =>
            {
                factoryCalled = true;
                throw new InvalidOperationException("must not be called");
            });

            var result = await controller.TestConnection(new AvaTaxSettings { ServiceUrl = "https://example.com", CompanyCode = "c" });

            Assert.IsType<BadRequestObjectResult>(result);
            Assert.False(factoryCalled);
        }

        [Fact]
        public async Task TestConnection_ClientError_ResponseHasNoErrorDetails()
        {
            var controller = CreateController(_ => throw new InvalidOperationException("internal-detail"));

            var result = await controller.TestConnection(new AvaTaxSettings { ServiceUrl = "https://sandbox-rest.avatax.com", CompanyCode = "c" });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.DoesNotContain("internal-detail", badRequest.Value?.ToString());
        }

        private static AvaTaxController CreateController(Func<IAvaTaxSettings, AvaTaxClient> factory)
        {
            var options = Options.Create(new AvaTaxSecureOptions { AccountNumber = "account", LicenseKey = "key" });

            return new AvaTaxController(
                NullLogger<AvaTaxController>.Instance,
                factory,
                Mock.Of<IOrdersSynchronizationService>(),
                Mock.Of<IAddressValidationService>(),
                Mock.Of<IPushNotificationManager>(),
                Mock.Of<IUserNameResolver>(),
                options);
        }
    }
}
