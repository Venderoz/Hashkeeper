# Moduł 2 (Cyberochrona): Argon2id jako ochrona sejfu Hashkeeper przed atakiem offline

Szkic sprawozdania zespołowego. Układ odpowiada szablonowi z Moodle: wprowadzenie, rozwinięcie, podsumowanie i wnioski, spis literatury. Surowe wyniki pomiarów są w [`modul-2-argon2id-wyniki.md`](modul-2-argon2id-wyniki.md), a narzędzie, które je wygenerowało, w [`tools/Hashkeeper.KdfLab`](../../tools/Hashkeeper.KdfLab).

## Polecenie

Z opisu modułu 2 na platformie RMS:

- 2.1. Przegląd dostępnych rozwiązań ochronnych (w tym oprogramowania), wybór jednego i uzasadnienie.
- 2.2. Praca laboratoryjna z wybranym rozwiązaniem: konfiguracja i wyniki testów.
- 2.3–2.4. Sprawozdanie zespołowe według szablonu, oddane jako PDF w Moodle.
- 2.5. Prezentacja zespołowa na dwóch ostatnich zajęciach.

Minimalny przebieg eksperymentu: zagrożenie i wymagania, porównanie co najmniej dwóch rozwiązań, środowisko i kryterium sukcesu, test przed i po (albo dwa porównywalne warianty), dowody, interpretacja, rekomendacja. Testy tylko na własnym sprzęcie, bez prawdziwego malware i bez cudzych usług.

Wybraliśmy własną ścieżkę (dopuszczoną w opisie): mechanizm ochronny z naszego projektu, czyli funkcję wyprowadzania klucza Argon2id w menedżerze haseł Hashkeeper.

## 1. Wprowadzenie

### 1.1 Chroniony zasób i zagrożenie

Hashkeeper szyfruje hasła użytkownika kluczem sejfu (Vault Key). Vault Key jest zapisany na dysku, a przy włączonej synchronizacji także na serwerze, tylko w postaci zaszyfrowanej kluczem Wrap Key. Wrap Key powstaje z hasła głównego (Master Password):

```
Master Key = Argon2id(NFKC(Master Password), salt, t = 3, m = 64 MiB, p = 1)
Wrap Key   = HKDF-SHA256(Master Key, "hashkeeper:v1:vault-key-wrap")
Vault Key  = XChaCha20-Poly1305-Decrypt(wrapped Vault Key, Wrap Key)
```

Zagrożenie: atakujący zdobywa kopię pliku sejfu (kradzież laptopa, kopia zapasowa, wyciek z serwera). Ma wtedy sól i zaszyfrowany Vault Key i może zgadywać hasło główne offline, bez limitu prób i bez logów. Poprawne zgadnięcie rozpoznaje po tym, że tag Poly1305 się zgadza. Jedyne, co go spowalnia, to koszt funkcji wyprowadzającej klucz (KDF).

W kategoriach NIST CSF 2.0 to funkcja PROTECT (PR.DS, ochrona danych w spoczynku). W modelu z materiałów A–B: zasób to hasła w sejfie, podatność to słabe hasło główne wybrane przez człowieka, zabezpieczenie to kosztowna KDF, a ryzyko zależy od tego, ile kosztuje atakującego jedna próba.

### 1.2 Cel i kryteria sukcesu

Cel: zmierzyć, o ile Argon2id utrudnia atak słownikowy i siłowy w porównaniu z brakiem KDF i z PBKDF2, i sprawdzić, czy implementacja odrzuca obniżenie parametrów.

| # | Kryterium | Próg |
|---|---|---|
| K1 | Koszt jednej próby rośnie w porównaniu z SHA-256 | co najmniej 10 000× |
| K2 | Odblokowanie sejfu przez użytkownika pozostaje szybkie | poniżej 1 s na zwykłym CPU |
| K3 | Atak równoległy wymaga dużej pamięci | około `m` RAM na każdą próbę w toku |
| K4 | Parametry słabsze od minimów v1 (lub absurdalnie duże) są odrzucane | 100% prób odrzuconych |
| K5 | Poprawne hasło otwiera sejf, każde inne nie | testy jednostkowe przechodzą |

## 2. Rozwinięcie

### 2.1 Przegląd rozwiązań

| Rozwiązanie | Typ | Odporność na GPU/ASIC | Dostępność w .NET | Licencja/koszt | Ograniczenia |
|---|---|---|---|---|---|
| Sam skrót (SHA-256 + sól) | brak rozciągania | żadna | wbudowane | darmowe | miliardy prób/s na GPU; nie nadaje się do haseł |
| PBKDF2-HMAC-SHA256 | rozciąganie czasem | słaba (mało pamięci) | wbudowane (`Rfc2898DeriveBytes`) | darmowe, zgodne z FIPS | OWASP zaleca 600 000 iteracji; GPU liczy je masowo równolegle |
| bcrypt | rozciąganie czasem + 4 KiB | średnia | biblioteka zewnętrzna | darmowe | hasło obcinane do 72 bajtów, mała stała pamięć |
| scrypt | pamięciożerna | dobra | biblioteka zewnętrzna | darmowe | parametry czasu i pamięci są ze sobą powiązane |
| **Argon2id** | pamięciożerna, zwycięzca PHC | dobra | NSec / libsodium | darmowe (MIT, ISC) | p = 1 w libsodium; koszt pamięci obciąża też klienta |

Wybraliśmy Argon2id, bo:

- RFC 9106 i OWASP Password Storage Cheat Sheet wskazują go jako pierwszy wybór,
- osobno ustawia się czas (`t`) i pamięć (`m`), więc koszt da się podnieść bez zmiany formatu sejfu,
- ta sama biblioteka (libsodium) działa w aplikacji Windows i w przeglądarce (WebAssembly),
- wymóg pamięci ogranicza, ile prób naraz zmieści atakujący na karcie graficznej.

PBKDF2 traktujemy jako główną alternatywę i wariant porównawczy w testach.

### 2.2 Środowisko testowe

- Sprzęt: Apple M3 Max, 16 rdzeni logicznych, 48 GB RAM, macOS 15.7.
- Oprogramowanie: .NET 10.0.8, NSec.Cryptography 26.4.0 (libsodium), kod Hashkeeper z gałęzi `modul-2-argon2id-lab` (opartej na `main`; klasa `Argon2idMasterKeyDeriver` bez zmian).
- Dane: wyłącznie syntetyczne. Narzędzie tworzy w pamięci sejf z losową solą i losowym Vault Key, zabezpieczony hasłem `Gliwice2026!`. Żaden prawdziwy sejf ani hasło nie biorą udziału w teście.
- Środowisko jest lokalne, bez sieci, więc zasada „tylko własne urządzenie” jest spełniona.

### 2.3 Konfiguracja

Testujemy trzy warianty KDF w tym samym łańcuchu (HKDF i XChaCha20-Poly1305 bez zmian):

1. **Przed** (brak ochrony): `SHA-256(salt || hasło)`.
2. **Alternatywa**: PBKDF2-HMAC-SHA256, 600 000 iteracji.
3. **Po** (Hashkeeper v1): Argon2id, t = 3, m = 64 MiB, p = 1 (docs/crypto.md §4.2).

### 2.4 Przebieg eksperymentu

Uruchomienie (wynik trafia do pliku Markdown):

```
dotnet run -c Release --project tools/Hashkeeper.KdfLab -- --out docs/lab/modul-2-argon2id-wyniki.md
dotnet test tests/Hashkeeper.Crypto.Tests -c Release
```

| Test | Co sprawdza | Kryterium |
|---|---|---|
| T1 | Mediana czasu jednej próby (15 pomiarów po rozgrzewce; SHA-256 mierzony w paczkach po 10 000, bo pojedyncze wywołanie jest poniżej rozdzielczości zegara) | K1, K2 |
| T2 | Atak słownikowy na syntetyczny sejf: 40 typowych haseł, właściwe na końcu listy | K1, K5 |
| T3 | Zgadywanie na 16 rdzeniach naraz (po rozgrzewce, każdy rdzeń dostaje swoją porcję haseł) i szczytowe zużycie RAM | K3 |
| T4 | Przegląd parametrów Argon2id (t, m) | strojenie kosztu |
| T5 | Ekstrapolacja: czas przejrzenia całej przestrzeni haseł na 1 rdzeniu (przypadek pesymistyczny dla atakującego; średnio połowa) | interpretacja |
| T6 | Próby obniżenia (i zawyżenia) parametrów | K4 |
| Testy jednostkowe | `Argon2idMasterKeyDeriverTests` (wektory referencyjne argon2-cffi, NFKC, granice) i `MasterPasswordUnlockTests` (cały łańcuch odblokowania) | K4, K5 |

### 2.5 Wyniki i dowody

Pełne tabele: [`modul-2-argon2id-wyniki.md`](modul-2-argon2id-wyniki.md). Najważniejsze liczby z przebiegu 2026-12-01:

| Wariant | Czas jednej próby | Prób/s (1 rdzeń) | Prób/s (16 rdzeni) | Dodatkowy RAM przy 16 próbach naraz |
|---|---:|---:|---:|---:|
| SHA-256 | 0,00017 ms | ~6,0 mln | ~50 mln | ~12 MiB |
| PBKDF2, 600k | 78 ms | 12,8 | 157 | ~0 MiB |
| Argon2id, 64 MiB | 66 ms | 15,2 | 130 | ~1028 MiB |

- **T1/K1**: Argon2id jest około 400 000× (dokładnie 396 000×) wolniejszy na próbę niż SHA-256. Spełnione.
- **T1/K2**: odblokowanie zajmuje około 66 ms. Spełnione z dużym zapasem.
- **T2**: wszystkie trzy warianty znalazły hasło `Gliwice2026!` po 40 próbach. SHA-256 potrzebował 1,2 ms, Argon2id 2,6 s. KDF nie chroni słabego hasła, które jest w słowniku, tylko spowalnia atak. Uwaga: T2 mierzy cały łańcuch (KDF, HKDF, próba odszyfrowania i obsługa wyjątku przy błędnym haśle), dlatego dla SHA-256 wychodzi tylko ~33 000 prób/s zamiast ~6 mln z T1. Prawdziwy atakujący porównałby sam tag i nie płaciłby tego narzutu. Przy Argon2id i PBKDF2 narzut jest pomijalny.
- **T3/K3**: 16 równoległych prób Argon2id zajęło około 1 GiB RAM (16 × 64 MiB). PBKDF2 i SHA-256 praktycznie nie zużywają pamięci. Spełnione. Na 16 rdzeniach PBKDF2 i Argon2id dały podobną przepustowość (157 i 130 prób/s). Różnica jest niewielka, a pomiar pochodzi z jednego krótkiego przebiegu, więc nie wyciągamy z niej wniosku.
- **T4**: koszt rośnie mniej więcej liniowo z `t` i z `m` (2× t daje ~2×, 4× m daje ~4,7×). Parametry da się podnieść w przyszłości, bo sejf zapisuje je razem z solą.
- **T5**: 8 małych liter: z SHA-256 około 10 godzin na jednym rdzeniu, z Argon2id około 430 lat. 10 000 najpopularniejszych haseł: 1,7 ms kontra 11 minut.
- **T6/K4**: wszystkie 5 prób z parametrami spoza zakresu (t = 1, m = 8 MiB, t = 17, m = 2 GiB) zostało odrzuconych wyjątkiem przed rozpoczęciem liczenia. Spełnione.
- **Testy jednostkowe/K5**: 124 z 124 testów `Hashkeeper.Crypto.Tests` przechodzi, w tym 10 nowych testów łańcucha odblokowania (poprawne hasło, 4 błędne hasła, inna sól, inne parametry, 3 próby obniżenia). Spełnione.

## 3. Podsumowanie i wnioski

**Przydatność i skuteczność.** Argon2id robi to, czego wymagamy: każda próba zgadnięcia kosztuje atakującego około 70 ms i 64 MiB pamięci, a użytkownik czeka na odblokowanie mniej niż 0,1 s. Implementacja w Hashkeeper nie pozwala serwerowi ani zmodyfikowanemu plikowi obniżyć tych parametrów.

**Ograniczenia testu.**

- Kryterium K2 sprawdziliśmy na szybkim procesorze (Apple M3 Max). Na typowym laptopie z Windows odblokowanie potrwa kilka razy dłużej, ale nadal powinno mieścić się w 1 s; warto to potwierdzić jednym przebiegiem na docelowym sprzęcie.
- Mierzyliśmy tylko CPU. Prawdziwy atakujący użyje GPU, na którym SHA-256 i PBKDF2 przyspieszają o rzędy wielkości. Przewagę Argon2id nad PBKDF2 na GPU (wymóg pamięci na każdą próbę) wykazujemy pośrednio przez T3 i opieramy na RFC 9106, a nie na własnym pomiarze GPU.
- Na CPU PBKDF2 z 600 000 iteracjami jest prawie tak samo kosztowny jak Argon2id. Różnica między nimi dotyczy sprzętu atakującego, a nie zwykłego procesora.
- T5 to ekstrapolacja dla jednego rdzenia. Atakujący z 1000 rdzeni skraca te czasy 1000×.
- Pomiar pamięci (próbkowanie working set co 2 ms) jest przybliżony.
- Jeden przebieg na jednej maszynie. Pomiar w przeglądarce (WebAssembly) nie był częścią tego testu.

**Odpowiedź na miniwyzwanie.** Jeden pozytywny wynik nie oznacza pełnej ochrony. T2 pokazuje, że Argon2id nie uratuje hasła, które jest w słowniku: atakujący znalazł je w 2,6 s. KDF podnosi koszt każdej próby, ale o bezpieczeństwie decyduje iloczyn kosztu próby i liczby prób, a liczbę prób wyznacza jakość hasła. Dlatego obrona musi być warstwowa (materiał B).

**Rekomendacje.**

1. Zostawić Argon2id z t = 3, m = 64 MiB jako domyślne parametry v1.
2. W aplikacji Tray wymuszać lub mocno zalecać silne hasło główne (np. ocena siły, sugestia 4+ słów Diceware). To jedyny sposób na wynik z wiersza T2.
3. Okresowo mierzyć czas odblokowania i podnosić `m` (np. do 128 MiB), dopóki odblokowanie mieści się w około 0,5 s także w przeglądarce. Mechanizm zapisanych parametrów już na to pozwala.
4. Utrzymać odrzucanie parametrów spoza zakresu i rejestrować (bez danych wrażliwych) nieudane próby odblokowania lub odrzucone parametry z serwera, zgodnie z OWASP Logging Cheat Sheet.
5. Chronić sam plik sejfu na poziomie systemu (BitLocker, uprawnienia), bo każda warstwa, która nie pozwala go wykraść, eliminuje atak offline w całości.

## 4. Spis literatury

1. NIST, *The NIST Cybersecurity Framework (CSF) 2.0*, NIST CSWP 29, 2024. https://doi.org/10.6028/NIST.CSWP.29
2. A. Biryukov, D. Dinu, D. Khovratovich, S. Josefsson, *RFC 9106: Argon2 Memory-Hard Function for Password Hashing and Proof-of-Work Applications*, IETF, 2021. https://www.rfc-editor.org/rfc/rfc9106
3. OWASP, *Password Storage Cheat Sheet*. https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html
4. OWASP, *Logging Cheat Sheet*. https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html
5. NIST, *SP 800-63B: Digital Identity Guidelines, Authentication and Lifecycle Management*. https://pages.nist.gov/800-63-4/sp800-63b.html
6. K. Moriarty, B. Kaliski, A. Rusch, *RFC 8018: PKCS #5: Password-Based Cryptography Specification Version 2.1* (PBKDF2), IETF, 2017. https://www.rfc-editor.org/rfc/rfc8018
7. NSec, dokumentacja `PasswordBasedKeyDerivationAlgorithm.Argon2id`. https://nsec.rocks/docs/api/nsec.cryptography.passwordbasedkeyderivationalgorithm
8. libsodium, *Password hashing (crypto_pwhash)*. https://doc.libsodium.org/password_hashing
9. Microsoft Learn, *Rfc2898DeriveBytes.Pbkdf2*. https://learn.microsoft.com/dotnet/api/system.security.cryptography.rfc2898derivebytes.pbkdf2
10. Hashkeeper, *Cryptography specification* (docs/crypto.md), §4 Master Key derivation.
