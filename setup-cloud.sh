#!/bin/bash
set -euo pipefail
apt-get update
apt-get install -y dotnet-sdk-10.0
dotnet --info
