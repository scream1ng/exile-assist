#!/usr/bin/env bash
set -euo pipefail
for project in Model App Tests Replay; do
  dotnet restore "$project" --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all \
    -p:NuGetAuditLevel=low -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905
done
