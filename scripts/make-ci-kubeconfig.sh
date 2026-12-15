#!/usr/bin/env bash
# Run ON the k3s server (EliteDesk) after `kubectl apply -f deploy/ci/ci-deployer.yaml`.
# Prints the base64 kubeconfig of the mcpfm-deployer ServiceAccount, for the KUBECONFIG secret.
# Best: pipe it so the value never reaches the terminal:
#   ./make-ci-kubeconfig.sh | gh secret set KUBECONFIG --repo leoferolive/FootballManagerMCP --env production
# (gh must be logged in on the server; otherwise run it with output to a file, copy it, and delete the file.)
# Optional: SERVER (default https://100.101.64.60:6443), NAMESPACE (default mcpfm).
set -euo pipefail

SERVER="${SERVER:-https://100.101.64.60:6443}"
NAMESPACE="${NAMESPACE:-mcpfm}"
K3S_KUBECONFIG="${K3S_KUBECONFIG:-/etc/rancher/k3s/k3s.yaml}"
KC=(kubectl --kubeconfig "$K3S_KUBECONFIG")

if [ -t 1 ]; then
  echo "Refusing to print the secret to a terminal. Pipe it (e.g. into 'gh secret set') or redirect to a file." >&2
  exit 1
fi

TOKEN="$("${KC[@]}" -n "$NAMESPACE" get secret mcpfm-deployer-token -o jsonpath='{.data.token}' | base64 -d)"
CA="$("${KC[@]}" config view --raw -o jsonpath='{.clusters[0].cluster.certificate-authority-data}')"
[ -n "$TOKEN" ] && [ -n "$CA" ] || { echo "token or CA is empty (was ci-deployer.yaml applied?)" >&2; exit 1; }

cat <<YAML | base64 -w0
apiVersion: v1
kind: Config
clusters:
  - name: k3s
    cluster:
      server: ${SERVER}
      certificate-authority-data: ${CA}
users:
  - name: mcpfm-deployer
    user:
      token: ${TOKEN}
contexts:
  - name: mcpfm-deployer@k3s
    context:
      cluster: k3s
      user: mcpfm-deployer
      namespace: ${NAMESPACE}
current-context: mcpfm-deployer@k3s
YAML
