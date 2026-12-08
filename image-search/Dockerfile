# Tìm kiếm theo ảnh (spec 7.3): FastAPI + open_clip ViT-B-32 on CPU + FAISS index on a volume
FROM python:3.12-slim

ENV PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1 PIP_NO_CACHE_DIR=1 \
    HF_HOME=/opt/models EMBEDDER=clip DATA_DIR=/data

WORKDIR /app
COPY requirements.txt requirements-clip.txt ./
RUN pip install --index-url https://download.pytorch.org/whl/cpu torch==2.5.1 \
 && pip install -r requirements.txt -r requirements-clip.txt

# Bake the model weights into the image: the container needs no internet at run time
RUN python -c "import open_clip; open_clip.create_model_and_transforms('ViT-B-32', pretrained='laion2b_s34b_b79k')"

COPY app ./app
RUN useradd --system --uid 10001 search && mkdir -p /data && chown search /data && chmod -R a+rX /opt/models
USER search

EXPOSE 8000
VOLUME ["/data"]
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD python -c "import urllib.request,sys; sys.exit(0 if urllib.request.urlopen('http://127.0.0.1:8000/health', timeout=4).status == 200 else 1)"
CMD ["uvicorn", "app.asgi:app", "--host", "0.0.0.0", "--port", "8000", "--workers", "1"]
