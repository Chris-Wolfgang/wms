type: fix

The version a client sends in `If-Match` now reaches the store for role and setting writes: a change saved between the check and the write, or on another API instance within its cache interval, is answered `412` instead of being overwritten.
