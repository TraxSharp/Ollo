# The egress proxy (squid: the only way out of the app's and the builds' networks; squid.conf says where to), and the
# ingress (socat: the Mac's 127.0.0.1:5400 to the app, which is on an internal network and cannot publish a port).
FROM ubuntu:26.04@sha256:d66b366dac61b575bee2aef07e9c26e8070096fbe84a3d4d3eb0da069b5d76db
RUN apt-get update && apt-get install -y --no-install-recommends squid socat && rm -rf /var/lib/apt/lists/*
COPY squid.conf /etc/squid/squid.conf
COPY --chmod=0755 start.sh /usr/local/bin/start-proxy
USER proxy
EXPOSE 3128
ENTRYPOINT ["/usr/local/bin/start-proxy"]
