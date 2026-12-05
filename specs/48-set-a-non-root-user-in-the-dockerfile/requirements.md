# Requirements

- REQ-1 (event): When the identity image starts with plain docker run and no --user option, the identity image shall run its main process with a uid that is not 0.
- REQ-2 (event): When the identity image starts alone without root, the identity image shall answer 200 on GET /api/health.
- REQ-3 (ubiquitous): The identity e2e suite shall pass against the identity image that runs without root.
- REQ-4 (event): When the identity image starts without root and without a tmpfs, the identity image shall allow its main process to write a file to /app/avatars.
