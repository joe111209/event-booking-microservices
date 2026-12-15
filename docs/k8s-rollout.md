# Kubernetes Rollout & Pod Replacement Verification

```bash
export N=<your_N>
export NS="scm-${N}"
export TAG="1.0.1"

kubectl get all,secret -n "$NS"

docker build -f Dockerfile.ServiceA -t "booking-service-${N}:${TAG}" .
kind load docker-image "booking-service-${N}:${TAG}"
kubectl set image deployment/booking-service booking-service="booking-service-${N}:${TAG}" -n "$NS"
kubectl rollout status deployment/booking-service -n "$NS" --timeout=120s
kubectl rollout history deployment/booking-service -n "$NS"

POD_NAME=$(kubectl get pod -l app=capacity-service -n "$NS" -o jsonpath='{.items[0].metadata.name}')
kubectl delete pod "$POD_NAME" -n "$NS"
kubectl wait --for=condition=Ready pod -l app=capacity-service -n "$NS" --timeout=120s
kubectl get pods -n "$NS" -o wide
```
