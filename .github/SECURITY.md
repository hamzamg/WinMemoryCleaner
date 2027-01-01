# Security Policy

Hey there! Thanks for checking out WinMemoryCleaner and caring about security.

## Reporting Security Issues

Even if you’re not sure it’s a real vulnerability, I’d rather hear from you than miss something important.

**If you notice a potential security problem, please:**
- **Email me directly at [igor.mundstein@gmail.com](mailto:igor.mundstein@gmail.com) for sensitive issues.**  
- You may also [use the “Report a security vulnerability” button on GitHub](https://github.com/IgorMundstein/WinMemoryCleaner/security/advisories/new) if available, or
- As a last resort, open an issue on this repo (please do **not** include sensitive details in public issues).

I aim to respond to security reports within **72 hours**.

## Supported Versions

Generally, only the latest version (main branch) is maintained and gets security updates.

## Disclosure Preference

If you find something sensitive, please avoid posting details publicly at first. Give me a chance to fix it—I'll try to respond and patch quickly.

## General Advice

- Download only from the official sources listed below.
- Never run unsigned, invalidly signed, or third-party-repackaged `WinMemoryCleaner.exe` files with Administrator privileges.

## Official Sources & Signature Verification

Official executables are distributed exclusively through [GitHub Releases](https://github.com/IgorMundstein/WinMemoryCleaner/releases), [WinGet](https://winstall.app/apps/IgorMundstein.WinMemoryCleaner) (`IgorMundstein.WinMemoryCleaner`), [Chocolatey](https://community.chocolatey.org/packages/winmemorycleaner) (`winmemorycleaner`), and [Scoop Extras](https://scoop.sh/#/apps?q=winmemorycleaner&o=true&dm=true&n=true):

```cmd
scoop bucket add extras
scoop install extras/winmemorycleaner
```

Every official release since v3.0.0 is signed via **SignPath Foundation** (`CN=SignPath Foundation, O=SignPath Foundation, L=Lewes, S=Delaware, C=US`) using a Code Signing certificate (`1.3.6.1.5.5.7.3.3`) from verified CI artifacts, with SHA-256 checksums published in `checksums.txt`. Verify before elevating:

1. Right-click `WinMemoryCleaner.exe` → **Properties** → **Digital Signatures** → select the signature → **Details**: confirm *"This digital signature is OK"* and the signer **SignPath Foundation**.
2. In PowerShell, confirm `Status` is `Valid`, the exact subject, and the Code Signing EKU:
   ```powershell
   $sig = Get-AuthenticodeSignature .\WinMemoryCleaner.exe
   $sig.Status
   $sig.SignerCertificate.Subject
   $sig.SignerCertificate.EnhancedKeyUsageList.ObjectId
   ```
3. Compare the file hash against the official `checksums.txt` from the same release:
   ```powershell
   Get-FileHash .\WinMemoryCleaner.exe -Algorithm SHA256
   ```

WMC's elevated self-updater fails closed when this signature or chain/revocation check does not pass. If verification fails, treat the file as unofficial and delete it.

## Build Dependencies

`src/packages.config` contains **development-only** packages (Roslyn/FxCop analyzers, reference assemblies, and NUnit 2.6.4 tests). The shipped executable has **zero external runtime NuGet dependencies** and is strong-named with `src/WinMemoryCleaner.snk`; source builds must keep that boundary.

## License

WinMemoryCleaner is open source under the GPL-3. Contributions and suggestions are always welcome!

---

Thanks for helping keep this project safe and friendly!
