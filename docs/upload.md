# Optional upload to your own service

Use **Upload…** on the preview and enter a compatible HTTPS endpoint you control. No endpoint is selected by default. Local saving and copying never upload an image. An optional Bearer token is held only in memory for that attempt and is not saved. You can remember the endpoint itself for next time; turn off **Remember this endpoint (not the token)** on your next upload to clear it. A remembered endpoint never enables automatic upload.

The endpoint must accept POST `multipart/form-data`, with the image in the `file` part (`capture.png`, `image/png`, up to 32 MiB). A successful response must contain JSON such as `{"url":"https://images.example.invalid/example.png"}` and an application/json-compatible content type. SharpCap doesn't follow redirects. Copy the returned link using **Copy link**; the link isn't opened automatically.

A server can retain a screenshot after it receives it. Cancelling locally does not retract a file already received by the server.

This is a custom endpoint interface, not a built-in Horobox or third-party integration. Historical providers are tracked separately in the parity roadmap.

## Optional link shortening

After an upload, choose **Shorten link…** only if you want to send the entire returned URL, including any query string, to a different service. Enter a direct HTTPS endpoint you control. The endpoint must accept POST JSON containing one `url` string and return JSON with a new HTTPS `url`. Nothing is sent until you click **Send link**. On failure or cancellation, the URL shown in the upload dialog stays unchanged.
