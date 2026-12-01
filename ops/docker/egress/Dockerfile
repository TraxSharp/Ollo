# The egress proxy (squid: the only way out of the app's and the builds' networks; squid.conf says where to), and the
# ingress (socat: the Mac's 127.0.0.1:5400 to the app, which is on an internal network and cannot publish a port).
FROM ubuntu:24.04@sha256:562111b88caa79c71391c0c4d3c2114a7d5c35915c20561fd893cb1e07929e6b
RUN apt-get update && apt-get install -y --no-install-recommends squid socat && rm -rf /var/lib/apt/lists/*
COPY squid.conf /etc/squid/squid.conf
COPY --chmod=0755 start.sh /usr/local/bin/start-proxy
USER proxy
EXPOSE 3128
ENTRYPOINT ["/usr/local/bin/start-proxy"]
