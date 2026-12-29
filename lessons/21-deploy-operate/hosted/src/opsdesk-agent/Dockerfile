# Only needed for container deployment or for hosting the agent yourself, for example on
# Azure Container Apps. Build for the platform that will run it:
#   docker build --platform linux/amd64 -t opsdesk-agent .
FROM python:3.13-slim

ENV PYTHONNOUSERSITE=1
WORKDIR /app

COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY . .
RUN useradd --create-home agent
USER agent

EXPOSE 8088
CMD ["python", "main.py"]
