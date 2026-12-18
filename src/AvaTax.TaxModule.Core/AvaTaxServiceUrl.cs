using System;
using System.Linq;

namespace AvaTax.TaxModule.Core
{
    /// <summary>
    /// Decides which Avalara service URLs may receive the account credentials.
    /// </summary>
    public static class AvaTaxServiceUrl
    {
        /// <summary>
        /// Avalara API hosts: production and sandbox.
        /// </summary>
        public static readonly string[] DefaultHosts = ["rest.avatax.com", "sandbox-rest.avatax.com"];

        /// <summary>
        /// Returns true when the URL is an absolute HTTPS URL on an Avalara API host or on a host listed in <see cref="AvaTaxSecureOptions.AllowedServiceHosts"/>.
        /// </summary>
        public static bool IsAllowed(string serviceUrl, AvaTaxSecureOptions options)
        {
            if (!Uri.TryCreate(serviceUrl, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(uri.UserInfo))
            {
                return false;
            }

            var allowedHosts = DefaultHosts.Concat(options?.AllowedServiceHosts ?? []);

            return allowedHosts.Any(host => string.Equals(host?.Trim(), uri.Host, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Throws when <see cref="IsAllowed"/> is false.
        /// </summary>
        public static void EnsureAllowed(string serviceUrl, AvaTaxSecureOptions options)
        {
            if (!IsAllowed(serviceUrl, options))
            {
                throw new InvalidOperationException(NotAllowedMessage);
            }
        }

        public const string NotAllowedMessage = "The Avalara service URL must be an HTTPS URL on an Avalara API host or on a host listed in the Tax:Avalara:AllowedServiceHosts configuration.";
    }
}
