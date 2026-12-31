type: fix

`api.cors.allowed_origins` refuses spellings a browser never sends (a trailing slash, an explicit default port, user information) with the reason, instead of saving an origin that can never match.
