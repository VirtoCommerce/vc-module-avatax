namespace AvaTax.TaxModule.Core
{
    public class AvaTaxSecureOptions
    {
        public string AccountNumber { get; set; }
        public string LicenseKey { get; set; }

        /// <summary>
        /// Hosts, in addition to the Avalara API hosts, that the Avalara service URL may point to (for example, a proxy).
        /// The account number and the license key are sent only to an HTTPS URL on one of these hosts.
        /// </summary>
        public string[] AllowedServiceHosts { get; set; }
    }
}
