#!/bin/bash

if [[ -z ${1:-} ]]; then
    echo "Usage: ./build.sh update"
    echo "       ./build.sh source"
    echo "       ./build.sh migrations"
    echo "       ./build.sh compile"
    echo "       ./build.sh audit"
    echo "       ./build.sh plugins [lidarr-bin-dir]"
    echo "       ./build.sh amd64"
    echo "       ./build.sh packages <image>"
    exit 1
fi

set -euo pipefail

# Upstream's target framework; keep plugincheck/plugincheck.csproj on the same one.
framework=net10.0

# Prints one lookup's value. GitHub and hotio.dev answer an occasional 503, so a failed lookup runs again from the start.
lookup() {
    local key=${1} command=${2} value attempt
    for attempt in 1 2 3; do
        if value=$(eval "${command}"); then
            printf '%s\n' "${value}"
            return 0
        fi
        echo "Lookup of ${key} failed, try ${attempt} of 3." >&2
        if (( attempt < 3 )); then
            sleep 20
        fi
    done
    return 1
}

if [[ ${1} == "update" ]]; then
    rm -f cache-page*.json
    cp meta.json meta.json.bak
    # A failed command must not leave some keys bumped and others stale.
    trap 'mv meta.json.bak meta.json' ERR
    commands=$(jq -r 'to_entries[] | [(.key),.value] | join("=")' < meta.json | grep '__command')
    while read -r line; do
        key="${line%%=*}"
        key="${key%__command}"
        command="${line#*=}"
        value=$(lookup "${key}" "${command}")
        json=$(cat meta.json)
        jq --sort-keys --arg key "$key" --arg value "$value" '.[$key] = $value' <<< "${json}" > meta.json
        echo "Result: [${key}] [${value}]"
    done <<< "${commands}"
    trap - ERR
    rm -f meta.json.bak cache-page*.json
fi

if [[ ${1} == "source" ]]; then
    lidarr_repo=$(jq -re '.lidarr_repo' < meta.json)
    lidarr_sha=$(jq -re '.lidarr_sha' < meta.json)
    pr_repo=$(jq -re '.pr_repo' < meta.json)
    read -r -a pr_branches <<< "$(jq -re '.pr_branches' < meta.json)"
    read -r -a pr_shas <<< "$(jq -re '.pr_shas' < meta.json)"
    if (( ${#pr_branches[@]} != ${#pr_shas[@]} )); then
        echo "meta.json lists ${#pr_branches[@]} pr_branches but ${#pr_shas[@]} pr_shas: run ./build.sh update." >&2
        exit 1
    fi
    rm -rf _src
    git clone --quiet --filter=blob:none --no-checkout "https://github.com/${lidarr_repo}.git" _src
    git -C _src fetch --quiet "https://github.com/${pr_repo}.git" "${pr_shas[@]}"
    git -C _src checkout --quiet --detach "${lidarr_sha}"
    # A branch may still carry a .github/README.md; keep the first so those never clash.
    git -C _src config merge.keepfirst.driver true
    # Branches adding translation keys at the same sorted spot keep both; the check after the merges catches a key set twice.
    printf '%s\n' ".github/README.md merge=keepfirst" "src/NzbDrone.Core/Localization/Core/en.json merge=union" > _src/.git/info/attributes
    # Merged in pr_branches order, so a failure names the branch that stopped fitting.
    for i in "${!pr_branches[@]}"; do
        if ! git -C _src -c user.name=build -c user.email=build@localhost merge --quiet --no-edit "${pr_shas[i]}"; then
            echo "${pr_repo} ${pr_branches[i]}@${pr_shas[i]:0:7} does not merge cleanly into ${lidarr_repo}@${lidarr_sha:0:7} after the branches listed before it: rebase it." >&2
            exit 1
        fi
    done
    en_json=src/NzbDrone.Core/Localization/Core/en.json
    if ! repeated=$(jq -nr --stream '[inputs | select(length == 2) | .[0][0]] | group_by(.) | map(select(length > 1)[0]) | join(" ")' < "_src/${en_json}"); then
        echo "The merged ${en_json} is not valid JSON." >&2
        exit 1
    fi
    if [[ -n ${repeated} ]]; then
        echo "The merged ${en_json} sets ${repeated} more than once: rebase one of the branches that add it." >&2
        exit 1
    fi
fi

if [[ ${1} == "source" || ${1} == "migrations" ]]; then
    lidarr_repo=$(jq -re '.lidarr_repo' < meta.json)
    lidarr_sha=$(jq -re '.lidarr_sha' < meta.json)
    # The live database records migrations by number only, so a PR migration at or below upstream's newest would be skipped or collide.
    migrations=src/NzbDrone.Core/Datastore/Migration
    upstream_max=$(git -C _src ls-tree --name-only "${lidarr_sha}" "${migrations}/" | sed -n 's|.*/\([0-9][0-9]*\)_[^/]*\.cs$|\1|p' | sort -n | tail -n 1)
    pr_numbers=$(git -C _src diff --name-only --diff-filter=A "${lidarr_sha}" HEAD -- "${migrations}/" | sed -n 's|.*/\([0-9][0-9]*\)_[^/]*\.cs$|\1|p' | sort -n)
    pr_min=$(sed -n 1p <<< "${pr_numbers}")
    if [[ -z ${upstream_max} ]]; then
        echo "No migrations found under ${migrations} in ${lidarr_repo}@${lidarr_sha:0:7}." >&2
        exit 1
    fi
    # 10# because 082 is not valid octal.
    if [[ -n ${pr_min} ]] && (( 10#${pr_min} <= 10#${upstream_max} )); then
        echo "PR migration ${pr_min} is not above upstream's ${upstream_max}: renumber it and fix the live database's VersionInfo first." >&2
        exit 1
    fi
    # Branches sharing a number merge cleanly, then FluentMigrator refuses to start.
    duplicates=$(uniq -d <<< "${pr_numbers}" | tr '\n' ' ')
    if [[ -n ${duplicates// /} ]]; then
        echo "PR migrations share a number (${duplicates% }): renumber one of them." >&2
        exit 1
    fi
    echo "Migrations: upstream ${lidarr_repo}@${lidarr_sha:0:7} up to ${upstream_max}, PR from ${pr_min:-none}"
fi

if [[ ${1} == "compile" ]]; then
    # Lidarr's version step puts the branch name in a sed replacement: a "/" ends it and an "&" rewrites it.
    if [[ -n ${BUILD_SOURCEBRANCHNAME:-} ]]; then
        export BUILD_SOURCEBRANCHNAME="${BUILD_SOURCEBRANCHNAME//[^A-Za-z0-9._-]/-}"
    fi
    (cd _src && ./build.sh --backend --frontend --packages -r linux-musl-x64 -f "${framework}")
    if [[ -n ${LIDARRVERSION:-} ]]; then
        python3 -I changelog.py "_src/_artifacts/linux-musl-x64/${framework}/Lidarr/changelog.json" ||
            echo "::warning::No changelog.json: Lidarr's Updates page shows upstream's changes instead."
    fi
    tar -czf lidarr.tar.gz -C "_src/_artifacts/linux-musl-x64/${framework}" Lidarr
fi

if [[ ${1} == "audit" ]]; then
    # The shipped projects; SDK 8 audits only direct packages unless told otherwise. Upstream's NuGetAuditSuppress still applies.
    for project in NzbDrone.Console/Lidarr.Console NzbDrone.Update/Lidarr.Update NzbDrone.Mono/Lidarr.Mono; do
        dotnet restore "_src/src/${project}.csproj" --force -v quiet -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=low -p:TreatWarningsAsErrors=false
    done | tee _src/audit-nuget.log
    # NU1900: the vulnerability data could not be read, so nothing was checked.
    if grep -q 'NU1900' _src/audit-nuget.log; then
        echo "NuGet could not read vulnerability data." >&2
        exit 1
    fi
    found=$(sed -nE "s/.*warning NU190[1-4]: Package '([^']+)' ([^ ]+) has a known ([a-z]+) severity vulnerability, (https:[^ ]+).*/\4 \1 \2 \3/p" _src/audit-nuget.log)
    # Production packages only; the dev tooling never reaches the image. yarn exits non-zero on any finding.
    (cd _src && yarn audit --groups dependencies --json) > _src/audit-yarn.log || true
    if ! grep -q '"type":"auditSummary"' _src/audit-yarn.log; then
        cat _src/audit-yarn.log >&2
        echo "yarn audit did not finish." >&2
        exit 1
    fi
    found+=$'\n'$(jq -r 'select(.type == "auditAdvisory") | .data.advisory | [.url, .module_name, .findings[0].version, .severity] | join(" ")' < _src/audit-yarn.log)
    remaining=$(awk 'NR == FNR { ignore[$1]; next } NF && !($1 in ignore)' audit-ignore.txt - <<< "${found}" | sort -u)
    if [[ -n ${remaining} ]]; then
        echo "Advisories not in audit-ignore.txt (advisory, package, version, severity):" >&2
        echo "${remaining}" >&2
        exit 1
    fi
    echo "Audit: no advisories outside audit-ignore.txt"
fi

if [[ ${1} == "plugins" ]]; then
    # The latest release of each plugin, against the compiled build: a type or member it uses that the build lacks fails it at load or call time.
    lidarr=${2:-_src/_artifacts/linux-musl-x64/${framework}/Lidarr}
    dotnet build plugincheck -c Release -v quiet -o _plugins/check
    for repo in $(jq -re '.plugin_repos' < meta.json); do
        dir=_plugins/${repo//\//_}
        tag=$(gh release view -R "${repo}" --json tagName --jq .tagName)
        rm -rf "${dir}"
        gh release download "${tag}" -R "${repo}" --pattern '*.net8.0.zip' -D "${dir}"
        unzip -q "${dir}"/*.zip -d "${dir}"
        for plugin in "${dir}"/Lidarr.Plugin.*.dll; do
            echo "${repo} ${tag}:"
            dotnet _plugins/check/plugincheck.dll "${plugin}" "${lidarr}"
        done
    done
fi

if [[ ${1} == "amd64" ]]; then
    while IFS= read -r line; do
        opts+=(--build-arg "$line")
    done <<< "$(jq -r 'to_entries[] | [(.key | ascii_upcase),.value] | join("=")' < meta.json | grep -v '__COMMAND')"
    image=$(basename "$(git rev-parse --show-toplevel)" | tr '[:upper:]' '[:lower:]')
    docker build --platform "linux/${1}" -f "./linux-${1}.Dockerfile" -t "${image}-${1}" "${opts[@]}" .
fi

if [[ ${1} == "packages" ]]; then
    image=${2:?Usage: ./build.sh packages <image>}
    docker run --quiet --rm --entrypoint="" -v "${PWD}/":/repo -e PACKAGES="/repo/packages.txt" "${image}" sh -c 'if grep -q alpine < /etc/os-release; then apk upgrade --no-cache --available >/dev/null 2>&1 && apk info --format json --fields name,version 2>/dev/null | jq -re '\''.[] | [.name, .version] | join("=")'\'' | sort > ${PACKAGES}; else export DEBIAN_FRONTEND=noninteractive && apt-get update >/dev/null 2>&1 && apt-get upgrade -y >/dev/null 2>&1 && dpkg-query --showformat="\${Package}=\${Version}\n" --show 2>/dev/null | sort > ${PACKAGES}; fi'
    upstream_image=$(jq -re '.upstream_image' < meta.json | sed 's/ghcr.io\///g')
    upstream_tag=$(jq -re '.upstream_tag' < meta.json)
    upstream_tag_sha=$(jq -re '.upstream_tag_sha' < meta.json)
    upstream_sha=${upstream_tag_sha//${upstream_tag}-/}
    upstream_names=$(curl -fsSL --retry 3 "https://raw.githubusercontent.com/${upstream_image}/${upstream_sha}/packages.txt" | cut -d= -f1)
    packages_txt=$(cat packages.txt)
    rm -f packages.txt && touch packages.txt
    while read -r line; do
        package="${line%%=*}"
        grep -qxF "${package}" <<< "${upstream_names}" || echo "${line}" >> packages.txt
    done <<< "${packages_txt}"
fi
