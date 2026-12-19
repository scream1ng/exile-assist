# Security and signing

Use the latest stable [GitHub release](https://github.com/scream1ng/exile-assist/releases/latest). The portable beta is unsigned. We are seeking SignPath Foundation support. No certificate has been issued for this project by the Foundation.

The maintainer, [scream1ng](https://github.com/scream1ng), is responsible for reviewing changes and releasing builds. GitHub Actions builds the Windows executable from source. The release workflow audits locked NuGet dependencies and scans the packaged executable, OCR libraries and accompanying files with ClamAV before publishing. See the [workflow logs](https://github.com/scream1ng/exile-assist/actions). Scanning cannot rule out all threats.

The updater checks the GitHub release URL, size and SHA-256 digest before extracting the executable and OCR libraries. These checks rely on GitHub and the repository account. A checksum alone does not authenticate the publisher.

If security software flags a file, keep protection enabled and stop using that build while investigating. For a security issue, use GitHub's private vulnerability reporting option if available. Otherwise open a public issue requesting a private contact channel without including exploit details, credentials or personal data. Include the affected version and scanner name if safe.
