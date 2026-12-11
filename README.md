# PaymentSample — rozliczenie wpłaty w .NET

Próbka backendu `PaymentModule` przyjmuje webhook PayU z powiadomieniem o statusie zamówienia płatności, sprawdza jego podpis (`OpenPayu-Signature`) i rozlicza zakończoną wpłatę (`COMPLETED`) dla zarejestrowanej próby płatności w PostgreSQL. Pierwsza wpłata rozlicza należność zamówienia, a wpłata pełnej kwoty z kolejnej próby tego zamówienia jest nadpłatą z oczekującym zwrotem. Jedna próba odpowiada jednemu zamówieniu PayU, więc druga transakcja tej samej próby jest sprawą do wyjaśnienia, a nie nadpłatą. Jedno potwierdzenie obsługuje jedna lokalna transakcja. Zapisuje ona wpłatę i wiadomość w outboksie (`PaymentSettled`), a przy nadpłacie także rekord zwrotu i polecenie `ExecuteRefund`. PayU ponawia powiadomienie, dopóki nie dostanie `200`, więc powtórzone powiadomienie niczego nie zmienia, również przy równoczesnych żądaniach.

Reguły procesu i miejsce próbki w rozwiązaniu opisuje [design doc](design-doc.md).

**Poza zakresem (świadomie):**
- przetwarzanie outboksu przez worker,
- aktualizacja zamówienia w `OrderModule`,
- rejestracja próby płatności u operatora,
- webhook Przelewy24 (inny kontrakt: podpis powiadomienia i obowiązkowe wywołanie `transaction/verify`),
- ścieżka zapasowa: odpytanie PayU o status po powrocie kupującego i synchronizacja płatności wiszących w `PENDING` (opisana w design doc),
- zapis spraw do wyjaśnienia (np. nieznana próba, niezgodna kwota) w osobnej tabeli; próbka loguje je jako ostrzeżenia,
- wykonanie zwrotu u operatora wraz z uzgadnianiem jego statusu,
- inbox powiadomień (opisany w design doc),
- koszyk, rezerwacja w aptece, dostawa i frontend,
- waluty inne niż PLN.

## Code highlights

Krótka ścieżka po miejscach, w których widać najważniejsze decyzje. Jeśli wolisz poznać kod samodzielnie, pomiń tę sekcję.

1. **Webhook i warstwa antykorupcyjna PayU:** [`PayUNotificationsController`](src/PaymentSample.Api/Payments/Controllers/PayUNotificationsController.cs) i [`PayUNotificationReader`](src/PaymentSample.Infrastructure.Payments/Providers/PayU/PayUNotificationReader.cs).
   - Autentyczność sprawdza podpis z nagłówka [`OpenPayu-Signature`](src/PaymentSample.Infrastructure.Payments/Providers/PayU/PayUSignature.cs) liczony z dokładnych bajtów treści, dlatego kontroler czyta surową treść zamiast modelu. Skróty porównywane są w stałym czasie.
   - Model, statusy i format kwoty PayU (grosze jako tekst) zostają w czytniku. Przypadek użycia dostaje tylko identyfikator próby (`extOrderId`), id transakcji i `Money`.
   - Kody odpowiedzi są dobrane do mechanizmu ponowień PayU: powiadomienie wysłane przez PayU dostaje inny kod niż `200` tylko z przyczyn przejściowych, które mijają bez wdrożenia (zajęta blokada, awaria). Wszystko inne, także błędny podpis i sprawy ostatecznie odrzucone, dostaje `200` i ostrzeżenie w logu.
   - Webhook nie wymaga uwierzytelnienia, więc treść ponad 64 KiB jest odrzucana kodem `413`, zanim kontroler sprawdzi podpis. Limit egzekwuje serwer (`[RequestSizeLimit]`), a kontroler zamienia jego wyjątek na `413` z ostrzeżeniem w logu zamiast błędu `500`. Powiadomienie PayU ma kilka KB, więc nigdy nie dostaje tego kodu.
2. **Przebieg rozliczenia:** [`PaymentSettlementService`](src/PaymentSample.Core.Payments/Settlements/Services/PaymentSettlementService.cs). Kolejność kroków jest decyzją projektową:
   - zapisaną wpłatę odtwarza z bazy bez blokady, bo powtórzone powiadomienia są normalnym ruchem;
   - nieznana próba i niezgodna kwota dostają ostateczną odpowiedź bez otwierania transakcji;
   - pod blokadą zamówienia czyta stan ponownie, bo mógł się zmienić od pierwszego odczytu;
   - o wyniku decyduje kolejno: ta sama transakcja (powtórka albo konflikt), wpłata już zapisana dla próby (konflikt), wpłata rozliczająca zamówienie (nadpłata) albo jej brak (rozliczenie).
3. **Blokada zamówienia:** [`PostgresDbLockProvider`](src/PaymentSample.Infrastructure.Payments/Persistence/Locks/PostgresDbLockProvider.cs). Transakcyjna blokada doradcza PostgreSQL po nazwie zamówienia. Limit oczekiwania (`lock_timeout`) obejmuje tylko instrukcję blokady i jest przywracany w tym samym wywołaniu, więc nie skraca późniejszego oczekiwania na równoległy zapis.
4. **Wyścig między zamówieniami:** `TryAddSql` w [`PostgresPaymentRepository`](src/PaymentSample.Infrastructure.Payments/Persistence/Repositories/PostgresPaymentRepository.cs). Blokada zamówienia nie chroni przed tą samą transakcją zgłoszoną dla innego zamówienia; rozstrzyga ją klucz unikalny `(provider, transaction_id)`. `ON CONFLICT` wskazuje tylko ten klucz, więc naruszenie innego klucza, czyli druga wpłata rozliczająca zamówienie albo druga wpłata tej samej próby, nadal kończy się błędem, a nie cichym pominięciem.
5. **Schemat jako druga linia obrony:** [`0001_create_payment_schema.sql`](src/PaymentSample.Database/Migrations/0001_create_payment_schema.sql). Domena `payment.amount` odrzuca kwotę z dokładnością większą niż grosz zamiast ją zaokrąglać, domeny słownikowe dopuszczają tylko znane kody, indeks częściowy `uq_payments_settled_order_id` pozwala na jedną wpłatę rozliczającą na zamówienie, a klucz `uq_payments_payment_attempt_id` na jedną wpłatę na próbę.
6. **Jawna transakcja:** [`ITransaction`](src/PaymentSample.Core.Payments/Transactions/ITransaction.cs). Zapisy i blokady wymagają transakcji w sygnaturze, więc w przypadku użycia widać, co jest atomowe. Zatwierdzenia nie da się anulować. [`PostgresTransactionManager`](src/PaymentSample.Infrastructure.Payments/Persistence/Transactions/PostgresTransactionManager.cs) używa izolacji `READ COMMITTED`, na której opiera się ponowny odczyt pod blokadą.
7. **Outbox:** [`OutboxMessage`](src/PaymentSample.Core.Payments/Settlements/Messages/OutboxMessage.cs) i [`OutboxPayloads`](src/PaymentSample.Infrastructure.Payments/Persistence/Outbox/OutboxPayloads.cs). Wiadomość zapisuje się w transakcji wpłaty. Koperta trafia do kolumn, a pola typu do `payload`, więc nowy typ wiadomości nie wymaga zmian w repozytorium. Nazwę typu (`MessageType`) deklaruje każda wiadomość, więc zmiana nazwy klasy nie zmienia kontraktu z odbiorcą.
8. **Model domeny:** [`Money`](src/PaymentSample.Core.Payments/Money.cs), [`PaymentAmountRules`](src/PaymentSample.Core.Payments/PaymentAmountRules.cs) i [`DictionaryValue`](src/PaymentSample.Core.Payments/DictionaryValue.cs). Kwota nigdy nie jest zaokrąglana, a `50` i `50.00` są równe. Wartość słownikowa to statyczna instancja z kodem dla bazy i nazwą do logów; kod nigdy nie odczytuje jej z tekstu.
9. **Logi:** [`PaymentSettlementLog`](src/PaymentSample.Core.Payments/Settlements/Services/PaymentSettlementLog.cs) dla rozliczenia i [`PayUNotificationLog`](src/PaymentSample.Api/Payments/Controllers/PayUNotificationLog.cs) dla powiadomień potwierdzonych bez rozliczenia. Strukturalne zdarzenia `LoggerMessage`. Identyfikatory zdarzeń służą jako stały klucz dla filtrów i alertów, np. alertu na serię błędnych podpisów. [`PaymentLogEvents`](src/PaymentSample.Core.Payments/PaymentLogEvents.cs) zawiera identyfikatory rozliczenia (1–99) i rezerwuje zakres 101–199 dla powiadomień operatorów, których identyfikatory leżą przy logach webhooka w API. Ostrzeżenie oznacza sprawę dla człowieka: nadpłatę do zwrotu, potwierdzenie sprzeczne z zapisanymi danymi, zakończoną wpłatę, której nie da się rozliczyć, żądanie bez poprawnego podpisu, nieczytelną lub za dużą treść albo blokadę zamówienia zajętą zbyt długo.
## Wymagania

- .NET 10 SDK (lub nowszy z runtime’ami .NET 10).
- Docker z Docker Compose. Compose uruchamia wyłącznie bazę PostgreSQL 18.7 na `127.0.0.1:55432`.
## Uruchomienie

1. **Baza.** Z katalogu głównego repozytorium: `docker compose up -d --wait`.
2. **Login i hasło do bazy.** Wklej zawartość [`database.json`](database.json) do User Secrets projektów `PaymentSample.Api`, `PaymentSample.Database` i `PaymentSample.IntegrationTests`. Jeśli plik ma już inne wpisy, dopisz obok nich sekcję `Database`. Dane są do środowiska lokalnego i zgodne z `docker-compose.yml`.
3. **Migracje i dane demo.** Uruchom projekt `PaymentSample.Database` z profilem *Migrate + demo data*. Program tworzy schemat `payment` i dodaje jedno zamówienie z dwiema próbami płatności. Ponowne uruchomienie niczego nie zmienia.
4. **API.** Uruchom projekt `PaymentSample.Api`. Swagger UI jest pod **http://localhost:5091/swagger** (tylko poza `Production`). Drugi klucz PayU do weryfikacji podpisu (`PayU:SecondKey`) jest w `appsettings.Development.json`; to fikcyjna wartość demo. Bez klucza aplikacja nie wystartuje.

**Testy** (Test Explorer albo `dotnet test`) wymagają działającego kontenera i User Secrets projektu testowego. Testy integracyjne tworzą na każdy przebieg tymczasową bazę `payment_sample_test_<guid>`, migrują ją i usuwają po zakończeniu, więc nie zmieniają danych demo.

### Bez IDE

```sh
docker compose up -d --wait
dotnet restore PaymentSample.slnx
dotnet build PaymentSample.slnx --no-restore
dotnet run --project src/PaymentSample.Database/PaymentSample.Database.csproj --no-build -- --seed-demo
dotnet test PaymentSample.slnx --no-build
dotnet run --project src/PaymentSample.Api/PaymentSample.Api.csproj --no-build
```

`dotnet run` korzysta z profili w `Properties/launchSettings.json`, które ustawiają środowisko `Development`.

## Wypróbowanie

Plik [`src/PaymentSample.Api/PaymentSample.Api.http`](src/PaymentSample.Api/PaymentSample.Api.http) zawiera powiadomienia PayU do uruchomienia w Visual Studio lub Riderze: pierwszą wpłatę, powtórzone powiadomienie, nadpłatę, status `PENDING`, sprzeczne dane, drugie zamówienie PayU dla opłaconej próby i nieznaną próbę oraz zmienioną treść ze starym podpisem. Wszystkie dostają `200`. Nadpłata i cztery ostatnie żądania zostawiają ostrzeżenie w logu API. Wykonuj je po kolei na świeżej bazie. Każde żądanie ma gotowy podpis `OpenPayu-Signature` (MD5 z treści i demonstracyjnego drugiego klucza), który obejmuje dokładne bajty treści, więc zmiana treści wymaga nowego podpisu. Swagger UI opisuje format powiadomienia i wszystkie kody odpowiedzi.

| Dane demo | Wartość |
|---|---|
| Zamówienie, należność 50.00 PLN | `11111111-1111-4111-8111-111111111111` |
| Pierwsza próba PayU — `payment_attempt_id`, wysyłany jako `extOrderId` | `33333333-3333-4333-8333-333333333301` |
| Druga próba PayU — `payment_attempt_id`, wysyłany jako `extOrderId` | `33333333-3333-4333-8333-333333333302` |

Wynik w bazie można odczytać łącząc się przy użyciu pgAdmin.

Kolumny słownikowe przechowują kody `smallint`, a nazwy nadaje im kod aplikacji: waluta `985` = PLN (numeryczny kod ISO 4217), operator `1` = PayU, `2` = Przelewy24, wynik `1` = Settled, `2` = Overpayment, status zwrotu `1` = Pending.

`docker compose down` zachowuje dane w wolumenie, a `docker compose down -v` je usuwa. Po resecie uruchom ponownie migracje (krok 3).

## Najważniejsze zachowania

- **Podpis zamiast pytania operatora.** Autentyczność powiadomienia potwierdza podpis z nagłówka `OpenPayu-Signature`: skrót z treści i drugiego klucza punktu płatności, liczony algorytmem z nagłówka (MD5 lub SHA-256). Powiadomienie bez poprawnego podpisu nie jest rozliczane. Odpytanie PayU o status zamówienia to ścieżka zapasowa, opisana w [design doc](design-doc.md#zakres-próbki-net). Każdy operator o innym kontrakcie dostałby własny webhook i własną warstwę antykorupcyjną; dla Przelewy24 obowiązkowym krokiem po powiadomieniu jest też wywołanie `transaction/verify`.
- **Identyfikator próby jako `extOrderId`.** Próba płatności powstaje przed wywołaniem PayU, a jej `payment_attempt_id` trafia do PayU jako `extOrderId`. Webhook znajduje więc próbę po tym identyfikatorze. Rejestracja płatności jest poza próbką, a dane demo zawierają dwie już zarejestrowane próby.
- **Tylko `COMPLETED` rozlicza.** PayU wysyła też powiadomienia `PENDING`, `WAITING_FOR_CONFIRMATION` i `CANCELED`. Webhook potwierdza je `200` i niczego nie zapisuje.
- **Status zwrotu `Pending`.** Zwrot nadpłaty jest zlecony, ale niewykonany. Rekord zwrotu i `ExecuteRefund` powstają w tej samej transakcji co wpłata. Wykonanie zwrotu należy do workera outboksu, którego próbka nie zawiera, więc `Pending` jest jedynym występującym statusem.
- **`200` dla wszystkiego, czego nie naprawi samo ponowienie.** PayU ponawia każde powiadomienie bez `200`. Nieznana próba, kwota niezgodna z próbą lub należnością, ten sam `orderId` PayU z innymi danymi, inny `orderId` PayU dla próby, która ma już wpłatę, i kwota, której nie da się zapisać, nie zmienią się przy powtórzeniu. Brak lub błędny podpis oraz podpisana treść, której nie da się odczytać, wynikają zwykle z konfiguracji lub kodu po naszej stronie, a ich poprawka wymaga wdrożenia i testów. Webhook potwierdza więc wszystkie te przypadki `200` i zapisuje ostrzeżenie w logu dla osoby z obsługi. Rozwiązanie produkcyjne ma dwa zabezpieczenia poza zakresem próbki: tabelę spraw do wyjaśnienia z danymi i przyczyną oraz synchronizację statusów w tle, która odpytuje PayU o płatności wiszące w `PENDING` i rozlicza wpłaty pominięte przez webhook.
- **Kody inne niż `200`.** Powiadomienie wysłane przez PayU dostaje je tylko z przyczyn, które mijają bez wdrożenia: `503`, gdy blokada zamówienia jest zbyt długo zajęta przez równoległe powiadomienie, i `500` przy nieoczekiwanym błędzie, np. zapisu. Baza pozostaje wtedy bez zmian, a PayU powtórzy powiadomienie. Treść ponad 64 KiB, której PayU nie wysyła, dostaje `413` bez sprawdzania podpisu. Odpowiedzi błędów mają format `ProblemDetails`.

## Struktura solucji

| Projekt                                     | Zawartość                                                                                                                                     |
| ------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| `src/PaymentSample.Api`                     | Host ASP.NET Core: webhook PayU, `ProblemDetails`, Swagger, rejestracja DI.                                                                   |
| `src/PaymentSample.Core.Payments`           | Przypadek użycia `PaymentSettlementService` i reguły rozliczenia, bez zależności od ASP.NET Core i PostgreSQL.                                |
| `src/PaymentSample.Infrastructure.Payments` | PostgreSQL (Npgsql, Dapper): transakcje, blokada zamówienia, repozytoria, outbox. Warstwa antykorupcyjna PayU: podpis i odczyt powiadomienia. |
| `src/PaymentSample.Database`                | Program migracyjny (DbUp) ze skryptami SQL i danymi demo.                                                                                     |
| `tests/PaymentSample.UnitTests`             | Testy jednostkowe modeli, podpisu i odczytu powiadomień PayU oraz reguł rozliczenia.                                                          |
| `tests/PaymentSample.IntegrationTests`      | Testy na PostgreSQL: migracje i schemat, równoczesne powiadomienia, webhook, błędy zapisu z powtórzeniem.                                     |

## Testy

- **Jednostkowe** są specyfikacją decyzji rozliczenia. Na atrapach repozytoriów sprawdzają każdy wynik `PaymentSettlementService`: rozliczenie, nadpłatę, powtórkę, konflikt, niezgodność, brak próby i przekroczenie czasu blokady, a także ponowny odczyt stanu pod blokadą zamówienia.
- **Jednostkowe** sprawdzają też podpis `OpenPayu-Signature` (wektor MD5 policzony niezależnie) i przekład powiadomienia PayU na dane rozliczenia.
- **Integracyjne** sprawdzają to, czego atrapy nie pokażą: równoczesne powiadomienia na prawdziwej blokadzie i unikalnych indeksach, wycofanie całej transakcji przy błędzie zapisu, izolację `READ COMMITTED`, ograniczenia schematu oraz odpowiedzi webhooka dla podpisu, statusów PayU i wyników rozliczenia.

Próbka sprawdza reguły na reprezentatywnych przykładach. W kodzie produkcyjnym zestaw rozszerzyłbym o:
- testy kontraktowe webhooka każdego operatora na jego środowisku testowym (sandbox), z prawdziwymi podpisanymi powiadomieniami,
- testy obciążeniowe równoczesnych potwierdzeń jednego zamówienia: czas oczekiwania na blokadę i wykorzystanie puli połączeń,
- testy migracji na kopii danych produkcyjnych przed wdrożeniem,
- testy workera outboksu: kolejność wiadomości zamówienia, ponowienia i wiadomości wymagające decyzji osoby z obsługi.
