type: fix

The OpenAPI document declares the problem every request can answer and the `If-Match` header of the writes that check it; the generated client throws `ApiProblem` with the error `code` instead of an exception that has only the status.
