type: fix

`GET /auth/roles/{id}` answers `304 Not Modified` to a matching `If-None-Match`, and role and setting reads carry `Cache-Control: private, no-cache` like the documentation says.
