# Harmony on Kubernetes (kustomize)

```
.k8s/
  base/                     namespace "harmony", common ConfigMap, Secret, infrastructure and Harmony services
    infra/                  MongoDB, RabbitMQ, Redis, Elasticsearch (StatefulSets + PVCs), Kibana, Aspire dashboard
    apps/                   api, automations, notifications, signalr, sourcecontrol, api-gateway, client
    secrets.env             development credentials -> Secret "harmony-secrets"
  overlays/
    sqlserver/              SQL Server StatefulSet + database settings for api / automations / notifications
    postgres/               PostgreSQL StatefulSet + database settings for api / automations / notifications
```

## Run on Docker Desktop

```powershell
# 1. images (docker compose tags them harmony-<service>:latest)
docker compose build

# 2. namespace + development certificate
kubectl create namespace harmony
kubectl create configmap cert-config-map -n harmony --from-file $env:USERPROFILE\.aspnet\https\harmony.pfx

# 3. everything (pick one database)
kubectl apply -k .k8s/overlays/sqlserver
# kubectl apply -k .k8s/overlays/postgres

kubectl get pods -n harmony -w
```

Before step 3, add `jwt-signing-key` to `harmony-secrets` (see [Secrets](#secrets)); without it the api pod stays in
`CreateContainerConfigError`.

| | |
|---|---|
| Harmony | http://localhost:7096 |
| Aspire dashboard (traces, metrics, logs) | http://localhost:18888 |
| Kibana | http://localhost:5601 |

## Upgrading from 3.0.0 or earlier

1. Generate a key of at least 32 bytes (`openssl rand -base64 48`) and add it to `harmony-secrets` as `jwt-signing-key`
   (see [Secrets](#secrets)).
2. Add `admin-email` (an administrator's email) and `admin-password` (a new password); if that account still has the
   published password, the Api replaces it at startup.
3. Behind an ingress or load balancer, add its network to the Api's `TrustedProxies` (see [Secrets](#secrets)).
4. `kubectl apply -k` your overlay. The Api migrates the database, then refuses tokens signed with the old key: every
   user signs in once.
5. Remove `AppConfiguration__Secret` from any custom configuration; it is ignored.

## Persistence

SQL Server, PostgreSQL, MongoDB, RabbitMQ, Redis and Elasticsearch are StatefulSets with `volumeClaimTemplates`
(`data-<statefulset>-0` PVCs on the default `hostpath` StorageClass). Deleting or restarting pods keeps the data.
`kubectl delete -k ...` keeps the PVCs as well; remove them explicitly to start from scratch:

```powershell
kubectl delete pvc -n harmony --all
```

## Secrets

`base/secrets.env` contains **development** credentials only. For any shared environment, replace its values or create
the `harmony-secrets` Secret yourself (same keys) and remove the `secretGenerator` from `base/kustomization.yaml`.
Database passwords are written into the volumes on first start - changing them later requires changing them in the database too.

The Api runs as Production: it creates no demo accounts, and its pod does not start until `harmony-secrets` has a
`jwt-signing-key`, which has no development default. Add `jwt-signing-key=<a key of at least 32 bytes, for example
from openssl rand -base64 48>` to `base/secrets.env` (or to your own `harmony-secrets`), and do not commit it. To create
the first administrator, also add `admin-email=<email>` and `admin-password=<12 to 128 characters>`; both are optional,
but set both or neither. Without them no account exists and nobody can sign in.

The Api trusts `X-Forwarded-For` only from `IdentityConfiguration__TrustedProxies__0` in `base/apps/api.yaml`, set to
Docker Desktop's pod network `10.1.0.0/16`. On another cluster, set it to that cluster's pod CIDR (kind: `10.244.0.0/16`;
`kubectl cluster-info dump | grep -m 1 cluster-cidr` shows it on most clusters). Behind an ingress or load balancer,
add its network as `IdentityConfiguration__TrustedProxies__1`.

Check what address the gateway sees for callers. If kube-proxy, a NodePort or LoadBalancer Service, or an ingress
rewrites the source address (SNAT) to one inside the pod network, then trusting the pod network trusts every caller's
own `X-Forwarded-For`, and the sign-in rate limit can be bypassed (spec #44, FR-351). In that case set
`externalTrafficPolicy: Local` on the gateway's Service, so the caller's address is kept, or narrow
`TrustedProxies__0` so that it does not contain the rewritten address.

The GitHub webhook secret has no development default. To receive GitHub webhooks, add `github-webhook-secret=<the
webhook's Secret on GitHub>` to `base/secrets.env` (or to your own `harmony-secrets`). Until then, SourceControl refuses
every webhook delivery with 503.
