# Hashkeeper KDF lab: results

- Date (UTC): 2026-12-01 16:23
- OS: macOS 15.7.9 (Arm64)
- CPU: Apple M3 Max, 16 logical cores
- Runtime: .NET 10.0.8
- Runs per measurement: 15 (after 1 warm-up), dictionary size: 40

## T1. Cost of one guess (single thread)

| KDF | Parameters | Median [ms] | Min [ms] | Max [ms] | Guesses/s (1 core) | Slower than SHA-256 |
|---|---|---:|---:|---:|---:|---:|
| SHA-256 | 1 hash, salt 16 B | 0.00017 | 0.00015 | 0.00064 | 6,037,918.1 | 1× |
| PBKDF2-HMAC-SHA256 | 600,000 iterations | 78.21 | 76.18 | 81.18 | 12.8 | 472,224× |
| Argon2id | t = 3, m = 64 MiB, p = 1 | 65.64 | 64.68 | 68.49 | 15.2 | 396,353× |

## T2. Dictionary attack on a synthetic vault (single thread)

Dictionary: 40 candidates, the vault password is the last one (`Gliwice2026!`).

| KDF | Guesses | Found | Time [s] | Guesses/s |
|---|---:|:---:|---:|---:|
| SHA-256 (1 hash, salt 16 B) | 40 | yes | 0.0012 | 32,951.6 |
| PBKDF2-HMAC-SHA256 (600,000 iterations) | 40 | yes | 3.0608 | 13.1 |
| Argon2id (t = 3, m = 64 MiB, p = 1) | 40 | yes | 2.6388 | 15.2 |

## T3. Parallel guessing on all 16 cores and peak memory

| KDF | Guesses | Time [s] | Guesses/s | Peak extra RAM [MiB] |
|---|---:|---:|---:|---:|
| SHA-256 (1 hash, salt 16 B) | 20,000,000 | 0.40 | 50,257,102.8 | 12 |
| PBKDF2-HMAC-SHA256 (600,000 iterations) | 128 | 0.82 | 156.7 | 0 |
| Argon2id (t = 3, m = 64 MiB, p = 1) | 128 | 0.99 | 129.9 | 1,028 |

## T4. Argon2id cost sweep (single thread)

| Parameters | Median [ms] | Relative to v1 default |
|---|---:|---:|
| t = 3, m = 64 MiB, p = 1 | 68.79 | 1.05× |
| t = 6, m = 64 MiB, p = 1 | 133.31 | 2.03× |
| t = 3, m = 128 MiB, p = 1 | 144.87 | 2.21× |
| t = 3, m = 256 MiB, p = 1 | 309.36 | 4.71× |
| t = 4, m = 512 MiB, p = 1 | 843.60 | 12.85× |

## T5. Worst case: time to try a whole password space (1 core of this machine, extrapolated from T1)

| Password space | Size | SHA-256 | PBKDF2-HMAC-SHA256 | Argon2id |
|---|---:|---:|---:|---:|
| 10 000 most common passwords | 1.0E+4 | 1.7 ms | 13.0 min | 10.9 min |
| 8 lowercase letters (26^8) | 2.1E+11 | 9.6 h | 518 years | 434 years |
| 8 letters + digits (62^8) | 2.2E+14 | 1.1 years | 541,116 years | 454,176 years |
| 4 Diceware words (7776^4) | 3.7E+15 | 19.2 years | 9.1E+6 years | 7.6E+6 years |

## T6. Downgrade attempts

| Requested parameters | Result |
|---|---|
| t = 1, m = 64 MiB | rejected (iterations) |
| t = 3, m = 8 MiB | rejected (memoryKiB) |
| t = 1, m = 1 MiB | rejected (iterations) |
| t = 17, m = 64 MiB | rejected (iterations) |
| t = 3, m = 2048 MiB | rejected (memoryKiB) |
