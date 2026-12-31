type: fix

A sign-in `returnUrl` containing a tab, a line break or another control character is refused: browsers drop them, which turned `/<tab>/host` into another site.
