#!/usr/bin/env bash
set -euo pipefail

ASSIGNMENT_NUMBER="${ASSIGNMENT_NUMBER:-4282}"
TAG="${IMAGE_TAG:-1.0.0}"
NS="scm-${ASSIGNMENT_NUMBER}"
LOG_FILE="pipeline-${NS}-$(date +%Y%m%d-%H%M%S).log"

exec > >(tee -a "$LOG_FILE") 2>&1

echo "[1/5] Building solution..."
dotnet build EventBookingMicroservices.sln --configuration Release

echo "[2/5] Running automated tests (stops immediately on failure)..."
dotnet test EventBookingMicroservices.sln --configuration Release --no-build

echo "[3/5] Building version-tagged Docker images..."
docker build -f Dockerfile.ServiceA -t "booking-service-${ASSIGNMENT_NUMBER}:${TAG}" .
docker build -f Dockerfile.ServiceB -t "capacity-service-${ASSIGNMENT_NUMBER}:${TAG}" .

echo "[4/5] Loading images into kind cluster..."
kind load docker-image "booking-service-${ASSIGNMENT_NUMBER}:${TAG}"
kind load docker-image "capacity-service-${ASSIGNMENT_NUMBER}:${TAG}"

echo "[5/5] Applying manifests to namespace ${NS}..."
sed "s/__N__/${ASSIGNMENT_NUMBER}/g" k8s/manifests.yaml | kubectl apply -f -
kubectl rollout status deployment/capacity-service -n "$NS" --timeout=120s
kubectl rollout status deployment/booking-service -n "$NS" --timeout=120s
echo "Pipeline succeeded. Log saved to ${LOG_FILE}"
