FROM rclone/rclone:1 AS rclone

FROM postgres:18
COPY --from=rclone /usr/local/bin/rclone /usr/local/bin/
COPY --from=rclone /etc/ssl/certs/ca-certificates.crt /etc/ssl/certs/
COPY backup.sh /usr/local/bin/backup
USER postgres
ENTRYPOINT ["backup"]
CMD ["agenda"]
