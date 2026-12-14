# Windows publisher signing for jthmz

The [Windows installer workflow](https://github.com/jthmz/xbox-bluetooth-reconnect/actions/workflows/installer.yml) has two separate checks.

- **Build provenance** links the installer’s SHA-256 digest to its source commit and GitHub Actions workflow. GitHub signs that record for every successful build.
- **Windows Authenticode** shows the verified publisher in Windows. It requires a public-trust code-signing identity. Select **Sign all Windows files with the verified Azure profile** when starting the workflow. A missing credential, invalid signature or missing timestamp stops that build.

## 1. Verify the publisher in Microsoft Azure

Only the account holder can complete the identity check. Keep identification, billing details, one-time links and documents in Microsoft’s verification flow.

1. Check [availability and identity requirements](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart) and [pricing](https://azure.microsoft.com/en-us/pricing/details/artifact-signing/) first. Billing starts on account creation.
2. In the [Azure portal](https://portal.azure.com/), create an **Artifact Signing** account and choose a supported region. Record its name and regional signing endpoint. For an individual, the current Microsoft route requires US or Canadian residency and an Individual billing account. Check that the legal name and sold-to address match your government ID. Organizations have separate country and business verification rules.
3. Use the **Artifact Signing Identity Verifier** role to request **Public Trust** validation. Use an email address you control and complete Microsoft’s emailed identity check. An organization may also need domain and business records. Microsoft determines the certificate identity. A GitHub handle by itself does not establish a verified publisher.
4. After approval, create a **Public Trust** certificate profile from that validation. Review the displayed legal identity and location before using it on a public binary.

## 2. Authorize this repository

Create an app registration in Microsoft Entra ID for the release workflow. Under **Certificates & secrets → Federated credentials**, add a GitHub Actions credential for the following repository and branch. Leave client secrets empty.

| Field | Value |
| --- | --- |
| Organization / owner | `jthmz` |
| Repository | `xbox-bluetooth-reconnect` |
| Entity | Branch `main` |
| Issuer | `https://token.actions.githubusercontent.com` |
| Subject | `repo:jthmz/xbox-bluetooth-reconnect:ref:refs/heads/main` |
| Audience | `api://AzureADTokenExchange` |

Assign the application's service principal the [Artifact Signing Certificate Profile Signer role](https://learn.microsoft.com/en-us/azure/artifact-signing/tutorial-assign-roles) scoped to this certificate profile. Protect write access to `main` and review workflow changes before enabling signing. See [GitHub’s Azure OIDC guide](https://docs.github.com/en/actions/how-tos/secure-your-work/security-harden-deployments/oidc-in-azure).

Create these six [GitHub Actions repository variables](https://github.com/jthmz/xbox-bluetooth-reconnect/settings/variables/actions). The values identify resources. Never use a client secret, password, private key or token as a variable.

| Variable | Value |
| --- | --- |
| `AZURE_CLIENT_ID` | Application (client) ID |
| `AZURE_TENANT_ID` | Directory (tenant) ID |
| `AZURE_SUBSCRIPTION_ID` | Subscription containing the signing account |
| `SIGNING_ENDPOINT` | Regional signing service URL from the account |
| `SIGNING_ACCOUNT` | Artifact Signing account name |
| `SIGNING_PROFILE` | Approved public-trust certificate profile name |

## 3. Build and verify

Run **Windows installer** from **main** with the publisher-signing checkbox selected. The job signs the two executables, then the MSI containing them, then the outer setup executable. It uses SHA-256 and a timestamp, verifies each signature, and tests installation and removal on a disposable runner. Download the resulting artifact and extract it before running these checks.

```powershell
Get-AuthenticodeSignature .\XboxBluetoothReconnect-Setup.exe |
    Format-List Status, SignerCertificate, TimeStamperCertificate
gh attestation verify .\XboxBluetoothReconnect-Setup.exe --repo jthmz/xbox-bluetooth-reconnect
```

Check for **Valid**, the expected certificate identity and a timestamp. Publish the exact verified file as a new release and record its checksum. A publisher signature does not guarantee that Windows will suppress reputation warnings.

For local builds with an existing trusted Windows certificate and the Windows SDK installed, use `build-installer.ps1 -SigningThumbprint <thumbprint>`. For a configured Azure workstation, use `-AzureDlib <path> -AzureMetadata <path>` with Microsoft’s [signing client and metadata](https://learn.microsoft.com/en-us/azure/artifact-signing/how-to-signing-integrations). Keep metadata outside the checkout.
