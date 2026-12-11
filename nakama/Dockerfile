# Go modülü, sunucuyla aynı sürümdeki pluginbuilder imajında derlenmelidir.
ARG NAKAMA_VERSION=3.42.0

FROM heroiclabs/nakama-pluginbuilder:${NAKAMA_VERSION} AS builder
ENV GO111MODULE=on CGO_ENABLED=1
WORKDIR /backend
COPY modules/ .
RUN go build --trimpath --buildmode=plugin -o ./knockheads.so

FROM heroiclabs/nakama:${NAKAMA_VERSION}
COPY --from=builder /backend/knockheads.so /nakama/data/modules/
COPY local.yml /nakama/data/
