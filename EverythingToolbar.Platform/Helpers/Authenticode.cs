using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.WinTrust;

namespace EverythingToolbar.Platform.Helpers
{
    public static class Authenticode
    {
        /// <summary>
        /// Checks that the file carries an intact Authenticode signature which chains up to a trusted root
        /// and was issued to the given organization.
        /// </summary>
        public static bool IsSignedBy(string path, string organization)
        {
            return HasTrustedSignature(path)
                && string.Equals(GetSignerOrganization(path), organization, StringComparison.OrdinalIgnoreCase);
        }

        private static unsafe bool HasTrustedSignature(string path)
        {
            fixed (char* filePath = path)
            {
                var file = new WINTRUST_FILE_INFO
                {
                    cbStruct = (uint)sizeof(WINTRUST_FILE_INFO),
                    pcwszFilePath = filePath,
                };
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)sizeof(WINTRUST_DATA),
                    dwUIChoice = WINTRUST_DATA_UICHOICE.WTD_UI_NONE,
                    fdwRevocationChecks = WINTRUST_DATA_REVOCATION_CHECKS.WTD_REVOKE_NONE,
                    dwUnionChoice = WINTRUST_DATA_UNION_CHOICE.WTD_CHOICE_FILE,
                    dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_VERIFY,
                };
                data.Anonymous.pFile = &file;

                var action = PInvoke.WINTRUST_ACTION_GENERIC_VERIFY_V2;
                var noWindow = new HWND(-1);
                var result = PInvoke.WinVerifyTrust(noWindow, ref action, &data);

                data.dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_CLOSE;
                PInvoke.WinVerifyTrust(noWindow, ref action, &data);

                return result == 0;
            }
        }

        private static string? GetSignerOrganization(string path)
        {
            try
            {
                using var signer = X509Certificate.CreateFromSignedFile(path);
                using var certificate = new X509Certificate2(signer);
                foreach (var name in certificate.SubjectName.EnumerateRelativeDistinguishedNames())
                {
                    if (name.HasMultipleElements)
                        continue;

                    const string organizationOid = "2.5.4.10";
                    if (name.GetSingleElementType().Value == organizationOid)
                        return name.GetSingleElementValue();
                }
            }
            catch (CryptographicException)
            {
                // Not signed
            }

            return null;
        }
    }
}
