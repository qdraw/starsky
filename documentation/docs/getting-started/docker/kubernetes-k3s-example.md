---
sidebar_position: 21
description: "Lessons from running Starsky on a single-node k3s Kubernetes cluster with GitOps: storage, ingress and upgrades."
title: "Starsky on k3s: Lessons from a Kubernetes Home Setup"
sidebar_label: "Kubernetes: lessons from a real k3s setup"
---

# Kubernetes: lessons from a real k3s setup

This page collects what works well in a long-running home setup of Starsky on a single-node
[k3s](https://k3s.io/) cluster, managed with GitOps (Argo CD). It complements the
[Kubernetes](kubernetes.md) guide. Hostnames, secrets and credentials are left out on purpose; use
your own values.

The setup has one web `Deployment`, several `CronJob`s that run the Starsky command line tools,
MariaDB, and a Traefik gateway in front.

## One image, several roles

The same image runs every role, only the command and the environment change:

| Role | Kind | Command | Schedule |
|---|---|---|---|
| Web UI and API | `Deployment` (1 replica) | image entrypoint | always on |
| Synchronize disk and database | `CronJob` | `/app/starskysynchronizecli` | nightly |
| Generate thumbnails | `CronJob` | `/app/starskythumbnailcli` | nightly |
| Import from Dropbox | `CronJob` | `/app/starskyimportercli --provider "<id>"` | several times a day |
| Database backup | `CronJob` | MariaDB dump | nightly |

Lessons:

- **Move heavy work out of the web pod.** Sync and thumbnail generation use a lot of CPU and memory.
  Run them as `CronJob`s with their own resource limits, so a nightly run cannot starve the web UI.
  The web pod still has `app__SyncOnStartup` enabled to pick up changes after a restart.
- **`concurrencyPolicy: Forbid`** on every job. Two overlapping syncs or thumbnail runs on the same
  folder only compete with each other.
- **Clean up finished jobs**: `ttlSecondsAfterFinished`, `successfulJobsHistoryLimit` and
  `failedJobsHistoryLimit` keep the namespace readable but leave enough history to read the logs.
- **Pin image versions** (`qdraw/starsky:v0.9.10`) for jobs and the demo; the web deployment can follow
  a nightly or unstable tag if you want to try new features, with the stable tag as a commented
  fallback in the manifest.
- Use `ASPNETCORE_ENVIRONMENT` per role (for example `...-web`, `...-sync`). This makes it possible
  to give each role its own settings and to tell the roles apart.

## Share one database, one thumbnail cache, one config

All roles must see the same state:

- The same `app__databaseConnection` comes from one Kubernetes `Secret`, never from the manifest.
- The thumbnail folder (`app__ThumbnailTempFolder`) is a `hostPath` shared by the web pod and the
  thumbnail job, so thumbnails generated at night are served by the web pod in the morning.
  Without a shared volume the jobs would generate files the web pod never sees.
- The same `ConfigMap` is mounted into every pod as `/app/appsettings.patch.json` with `subPath`.
  `appsettings.patch.json` patches the shipped `appsettings.json`, so you keep one source of truth
  for settings such as `Structure`, `ImportTransformation`, `ReadOnlyFolders` and
  `CloudImport` and do not repeat them as environment variables in every manifest.
- Environment variables are still the right place for secrets and per-role switches.

## Storage layout

- `hostPath` volumes with `type: DirectoryOrCreate` work well on a single node. Keep originals,
  thumbnail cache, publish templates and logs in separate folders so you can back them up and size
  them separately.
- Make the container user and the files match: `runAsUser`/`runAsGroup` `1000` as in the
  [Kubernetes](kubernetes.md) guide, and an `fsGroup` that matches the group that owns the shared
  data folder (in this setup `fsGroup` is `911`, different from the user id).
- **Archive on a second disk**: `app__storageFolder` points to the folder that receives new photos.
  Older years can live elsewhere with `storageFolderMappings` (for example `"/2010": "/mnt/archive/2010"`)
  together with `ReadOnlyFolders` for the years that must never change. Mount the archive volume in
  every pod that needs it (the web pod and the sync job).
- `SyncIgnore` skips folders that are not photos (for example a folder with face-recognition data).

## Health checks and resources

- Both probes use `GET /api/health`. In this setup: readiness after 15 s, liveness after 30 s, a
  60 s period and `failureThreshold: 5`, so a slow start or a busy indexer does not cause a restart
  loop.
- Photo libraries need memory. The web pod requests 3 Gi and has a limit of 5 Gi; the thumbnail job
  has a limit of about 5 Gi. The web pod runs with a low CPU limit, the jobs are given more.
- Set `app__maxDegreesOfParallelism` to a value that fits the CPU limit.
- Switch off what you do not need on a server: `app__checkForUpdates` and package telemetry are set
  to `false`, and the OpenAPI endpoint is off.
- OpenTelemetry (`app__OpenTelemetry__*`) works with any OTLP endpoint; keep the auth header in a
  `Secret`.

## Ingress with the Gateway API

The setup moved from `Ingress` to the Kubernetes
[Gateway API](https://gateway-api.sigs.k8s.io/) with Traefik:

- One `Gateway` with a plain HTTP listener and an HTTPS listener per hostname; certificates are
  issued by cert-manager (`cert-manager.io/cluster-issuer` annotation on the `Gateway`, with
  `enableGatewayAPI` on in cert-manager).
- Every application has an `HTTPRoute` that points at the `Gateway`. The same app can have several
  routes, for example one for a hostname and one for a path prefix (`/starsky`) on another host.
- Things without a Gateway API equivalent stay as Traefik `Middleware` and are attached with an
  `ExtensionRef` filter: a request body limit, an IP allow list and forward authentication.
- Use Argo CD sync waves (`argocd.argoproj.io/sync-wave: "-1"`) so the `Gateway` and the middlewares
  exist before the routes that reference them.

### Request body limit and chunked uploads

Starsky now accepts at most 100 MB per upload or import request and sends larger files in chunks to
`POST /api/upload/chunk` (see [Import](../../features/import/import.md#large-files-and-zip-archives)).
So a body limit of 100 MiB (`maxRequestBodyBytes: 104857600`) on the route is enough, and it
is also a safe upper bound for the proxy. A chunk is at most 100,000,000 bytes, which fits in it.

```yaml
apiVersion: traefik.io/v1alpha1
kind: Middleware
metadata:
  name: max-body-100m
spec:
  buffering:
    maxRequestBodyBytes: 104857600
```

Reference it from the `HTTPRoute`:

```yaml
filters:
  - type: ExtensionRef
    extensionRef:
      group: traefik.io
      kind: Middleware
      name: max-body-100m
```

Use a smaller limit (for example 10 MB) on routes that do not take uploads.

## Practical notes

- Realtime updates and the disk watcher are enabled on the `hostPath` volumes. On network
  filesystems the polling file watcher (`DOTNET_USE_POLLING_FILE_WATCHER`, see the [Docker](docker.md)
  guide) is the safer option.
- **Jobs that do not need a volume should not mount it.** The sync job only needs the originals and
  the config; it does not need the thumbnail folder unless it also generates thumbnails.
- Keep the database backup `CronJob` next to the application manifests, so restoring is part of the
  same repository.
- Treat the manifests as the source of truth: change the image tag in Git, let Argo CD roll it out.
