# Requirements

- REQ-1 (unwanted): If the userId segment of a GET request to /api/profile/avatar is not a Guid, then the identity API shall respond with status 404.
- REQ-2 (unwanted): If an uploaded avatar file does not begin with the signature of a jpeg, png, gif or webp image, then the identity API shall respond with status 400 and store no file.
- REQ-3 (unwanted): If the extension of an uploaded avatar file does not match the image type found in its content, then the identity API shall respond with status 400 and store no file.
- REQ-4 (event): When a user uploads a valid avatar image, the identity API shall keep exactly one avatar file for that user and serve the new image on the next GET of that avatar.
- REQ-5 (event): When the identity API serves an avatar image, the identity API shall include the response header X-Content-Type-Options with the value nosniff.
- REQ-6 (event): When a user uploads a valid jpeg, png, gif or webp avatar image, the identity API shall respond with status 200.
