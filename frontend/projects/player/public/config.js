// Deploy-time settings, read before the app starts. In production the container writes this file from
// FILLIN_API_BASE_URL (see frontend/docker/40-fillin-config.sh). Empty apiBaseUrl = same origin (/api).
window.__FILLIN_CONFIG__ = { apiBaseUrl: '' };
