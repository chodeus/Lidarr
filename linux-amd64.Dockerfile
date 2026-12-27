# syntax=docker/dockerfile:1@sha256:572cebbc2b15e6f84c077742952674889cb63cd5e9b80abdffcbe587b6f19183
# check=skip=InvalidDefaultArgInFrom
ARG UPSTREAM_IMAGE
ARG UPSTREAM_TAG
ARG UPSTREAM_DIGEST

FROM ${UPSTREAM_IMAGE}:${UPSTREAM_TAG}@${UPSTREAM_DIGEST}
EXPOSE 8686
ARG IMAGE_STATS
ENV IMAGE_STATS=${IMAGE_STATS} WEBUI_PORTS="8686/tcp"

RUN apk add --no-cache libintl sqlite-libs icu-libs chromaprint

ARG VERSION
ARG VERSION_BRANCH
ARG PACKAGE_VERSION=${VERSION}

# lidarr.tar.gz comes from ./build.sh compile.
RUN --mount=type=bind,source=lidarr.tar.gz,target=/tmp/lidarr.tar.gz \
    mkdir "${APP_DIR}/bin" && \
    tar xzf /tmp/lidarr.tar.gz -C "${APP_DIR}/bin" --strip-components=1 && \
    rm -rf "${APP_DIR}/bin/Lidarr.Update" && \
    rm -f "${APP_DIR}/bin/fpcalc" && \
    echo -e "PackageVersion=${PACKAGE_VERSION}\nPackageAuthor=[chodeus](https://github.com/chodeus)\nUpdateMethod=Docker\nBranch=${VERSION_BRANCH}" > "${APP_DIR}/package_info" && \
    chmod -R u=rwX,go=rX "${APP_DIR}"

COPY root/ /
RUN find /etc/s6-overlay/s6-rc.d -name "run*" -execdir chmod +x {} +
