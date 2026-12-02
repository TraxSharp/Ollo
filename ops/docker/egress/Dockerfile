# The egress proxy (squid: the only way out of the app's and the builds' networks; squid.conf says where to), and the
# ingress (socat: the Mac's 127.0.0.1:5400 to the app, which is on an internal network and cannot publish a port).
FROM ubuntu:25.10@sha256:7cc5e35f6567ee8c66d2abb4aab0fd866669e6207c237c3a8f0947a5c7f17092
RUN apt-get update && apt-get install -y --no-install-recommends squid socat && rm -rf /var/lib/apt/lists/*
COPY squid.conf /etc/squid/squid.conf
COPY --chmod=0755 start.sh /usr/local/bin/start-proxy
USER proxy
EXPOSE 3128
ENTRYPOINT ["/usr/local/bin/start-proxy"]
