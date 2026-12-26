type: fix

`wms-migrate --script` works with an encrypted connection string and no key ring: it opens no connection, so it no longer tries to decrypt it.
