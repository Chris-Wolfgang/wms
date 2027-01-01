type: fix

The console's content-security policy admits Blazor's import map with a per-response nonce (browsers blocked it, so script modules lost their cache-busting names) and allows connections to the console's own origin only, not WebSockets to any host.
