pipeline {
    agent any

    environment {
        ASSIGNMENT_NUMBER = '4282'
        NAMESPACE         = 'scm-4282'
        IMAGE_TAG         = "1.0.${BUILD_NUMBER}"
        LOG_FILE          = "pipeline-scm-4282-${BUILD_NUMBER}.log"
    }

    stages {
        stage('Build & Test') {
            steps {
                sh '''
                    set -euo pipefail
                    dotnet restore EventBookingMicroservices.sln | tee -a "$LOG_FILE"
                    dotnet build EventBookingMicroservices.sln --configuration Release --no-restore | tee -a "$LOG_FILE"
                    dotnet test EventBookingMicroservices.sln --configuration Release --no-build --logger "trx;LogFileName=test-results.trx" | tee -a "$LOG_FILE"
                '''
            }
        }

        stage('Build Docker Images') {
            steps {
                sh '''
                    set -euo pipefail
                    docker build -f Dockerfile.ServiceA -t "booking-service-${ASSIGNMENT_NUMBER}:${IMAGE_TAG}" . | tee -a "$LOG_FILE"
                    docker build -f Dockerfile.ServiceB -t "capacity-service-${ASSIGNMENT_NUMBER}:${IMAGE_TAG}" . | tee -a "$LOG_FILE"
                '''
            }
        }

        stage('Load Images to Kind') {
            steps {
                sh '''
                    set -euo pipefail
                    kind load docker-image "booking-service-${ASSIGNMENT_NUMBER}:${IMAGE_TAG}" | tee -a "$LOG_FILE"
                    kind load docker-image "capacity-service-${ASSIGNMENT_NUMBER}:${IMAGE_TAG}" | tee -a "$LOG_FILE"
                '''
            }
        }

        stage('Deploy to Kubernetes') {
            steps {
                sh '''
                    set -euo pipefail
                    kubectl apply -f k8s/manifests.yaml | tee -a "$LOG_FILE"
                    kubectl set image deployment/capacity-service capacity-service="capacity-service-${ASSIGNMENT_NUMBER}:${IMAGE_TAG}" -n "$NAMESPACE" | tee -a "$LOG_FILE"
                    kubectl set image deployment/booking-service booking-service="booking-service-${ASSIGNMENT_NUMBER}:${IMAGE_TAG}" -n "$NAMESPACE" | tee -a "$LOG_FILE"
                    kubectl rollout status deployment/capacity-service -n "$NAMESPACE" --timeout=120s | tee -a "$LOG_FILE"
                    kubectl rollout status deployment/booking-service -n "$NAMESPACE" --timeout=120s | tee -a "$LOG_FILE"
                '''
            }
        }
    }

    post {
        always {
            archiveArtifacts artifacts: "${LOG_FILE},**/TestResults/*.trx", allowEmptyArchive: true
        }
    }
}

