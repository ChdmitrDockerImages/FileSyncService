#!/bin/env bash

set -e

# Build
docker build -t filesync_service .

mkdir -p ./docker/data ./docker/log

# Запуск
docker run -it --rm \
  -p 8080:8080 \
  -v "$(pwd)/docker/data":/data \
  -v "$(pwd)/docker/log":/log \
  -v "$(pwd)/docker_config.yml":/app/config.yml:ro \
  -e TEST_USERNAME="${TEST_USERNAME:-admin}" \
  -e TEST_PASSWORD="${TEST_PASSWORD:-admin}" \
  --name filesync \
  filesync_service --sync-at-start
