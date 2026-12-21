// Minimal Linux/macOS replacement for Sparkle's `sign_update`, built on the same
// ed25519 C sources Sparkle uses (Vendor/ed25519-sparkle, zlib license). Unlike
// openssl it also handles the old 96-byte key format, whose private key is
// already hashed and has no recoverable seed.
//
// Usage: sparkle-sign <raw-key-file> <file-to-sign>   -> prints base64 signature
//        sparkle-sign <raw-key-file> --public          -> prints base64 public key
// <raw-key-file> holds the base64-decoded key: 32 bytes (seed) or 96 bytes (old format).
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "ed25519.h"

static unsigned char *read_file(const char *path, size_t *len) {
  FILE *f = fopen(path, "rb");
  if (!f) { fprintf(stderr, "cannot open %s\n", path); exit(1); }
  size_t cap = 1 << 20, n = 0;
  unsigned char *buf = malloc(cap);
  size_t r;
  while ((r = fread(buf + n, 1, cap - n, f)) > 0) {
    n += r;
    if (n == cap) { cap *= 2; buf = realloc(buf, cap); }
  }
  fclose(f);
  *len = n;
  return buf;
}

static void print_b64(const unsigned char *d, size_t n) {
  static const char t[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
  for (size_t i = 0; i < n; i += 3) {
    unsigned v = d[i] << 16 | (i + 1 < n ? d[i + 1] << 8 : 0) | (i + 2 < n ? d[i + 2] : 0);
    putchar(t[v >> 18 & 63]); putchar(t[v >> 12 & 63]);
    putchar(i + 1 < n ? t[v >> 6 & 63] : '='); putchar(i + 2 < n ? t[v & 63] : '=');
  }
  putchar('\n');
}

int main(int argc, char **argv) {
  if (argc != 3) { fprintf(stderr, "usage: %s <raw-key-file> <file|--public>\n", argv[0]); return 2; }
  size_t klen; unsigned char *key = read_file(argv[1], &klen);
  unsigned char priv[64], pub[32];
  if (klen == 32) ed25519_create_keypair(pub, priv, key);
  else if (klen == 96) { memcpy(priv, key, 64); memcpy(pub, key + 64, 32); }
  else { fprintf(stderr, "key must be 32 or 96 bytes, got %zu\n", klen); return 1; }
  if (strcmp(argv[2], "--public") == 0) { print_b64(pub, 32); return 0; }
  size_t mlen; unsigned char *msg = read_file(argv[2], &mlen);
  unsigned char sig[64];
  ed25519_sign(sig, msg, mlen, pub, priv);
  print_b64(sig, 64);
  return 0;
}
