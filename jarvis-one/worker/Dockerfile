FROM python:3.13-slim
WORKDIR /app
RUN mkdir /data && chown 10001:10001 /data
COPY day_worker.py index.html /app/
ENV HOST=0.0.0.0 PORT=8787 DB_PATH=/data/jobs.sqlite PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1
USER 10001:10001
VOLUME ["/data"]
EXPOSE 8787
CMD ["python","-I","-B","day_worker.py"]
