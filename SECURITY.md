# Security policy

## Reporting a vulnerability

Please do not open a public issue. Use GitHub's private vulnerability reporting: open the **Security** tab of this repository and choose **Report a vulnerability**.

Include the affected package and version, how to reproduce it and what an attacker could do. You will get an answer as soon as the maintainer can give one; this is a volunteer project without a guaranteed response time.

## Supported versions

Only the latest release receives fixes.

## Scope

The MassTransit adapter uses MassTransit v8, whose maintainers stop supporting it after December 31, 2026. Vulnerabilities in MassTransit itself cannot be fixed here.

IntegrationFlow is a testing library. Its containers use well-known default passwords and are meant for disposable test environments. Do not expose them to untrusted networks or use them for real data.
