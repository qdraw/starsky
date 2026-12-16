---
description: "Health checks, version checks and update notifications in Starsky: /api/health, /api/health/details, check-for-updates and release-info."
title: "Health Checks and Update Notifications in Starsky"
sidebar_label: "Health and updates"
---

# Health and updates

Starsky has endpoints to monitor the application and to check whether a newer version is available.

## Health

| Endpoint | Login | Description |
|---|---|---|
| `GET` or `HEAD /api/health` | No | Returns `Healthy` with status `200`, or the status text with `503` when a component has an error. The check times out after 10 seconds |
| `GET /api/health/details` | Yes | The same check, with a JSON list of every component and its message. Returns `503` when not healthy |
| `POST /api/health/version` | No | Checks if the client app version matches the API. Send `?version=` or the `x-api-version` header. `200` is a match, `202` means the client must be upgraded, `400` a missing or invalid version |

Use `/api/health` for Docker, Kubernetes or uptime probes, see
[Kubernetes](../getting-started/docker/kubernetes.md). The response does not include any details, so
it is safe to expose. Use `/api/health/details` when the check fails and you want to know why, and see
[Troubleshooting](../getting-started/troubleshooting/index.md) for the known error messages.

## Update notifications

When `CheckForUpdates` is enabled (default `true`), Starsky asks GitHub if a newer release exists and
the interface shows a message.

| Endpoint | Description |
|---|---|
| `GET /api/health/check-for-updates?currentVersion=` | `200` current version is the latest, `202` an update is available, `206` no releases found, `208` the feature is disabled, `400` the request or version is not valid. The response is cached by the browser |
| `GET /api/health/release-info?v=` | Release notes for a specific version. Cached for a week when `v` is set |

Set `CheckForUpdates` to `false` to disable the check, for example on a server without internet
access. See [Config options](../getting-started/configuration/config-options.md).

Both endpoints work without logging in and are rate limited, see `UseRateLimiting` in the
[web application settings](../advanced-options/starsky/starsky/readme.md#recommend-settings).
