# Zamówienie z apteki z dostawą kurierską

Zadanie wymaga opisania rezerwacji, płatności online, odbioru paczki z apteki i doręczenia. Kupujący ma mieć dostęp do statusu dostawy i bieżącej pozycji kuriera.
## Założenia

- Zamówienie realizuje jedna apteka. W sieci placówek zamówienie mogłaby przejąć inna apteka, gdy w pierwszej zabraknie produktu.
- Zakładam, że apteka chciałaby móc prowadzić sprzedaż stacjonarną niezależnie od dostępności Internetu i systemu sprzedaży online
- System apteki obsługuje wspólny zapas dla kasy i sklepu internetowego. Potwierdzona rezerwacja blokuje zamówioną ilość również przy sprzedaży stacjonarnej.
- Kupujący wybiera usługę kurierską i widzi przed zakupem, czy oferuje ona mapę na żywo.
- W scenariuszu podstawowym korzystamy z DPD Polska i PayU.
- Zakładam że system nie obsługuje płatności częściowych (więcej niż jedna płatność pokrywająca zobowiązanie za zamówienie)
- Zakładamy, że po utworzeniu przesyłki DPD udostępnia jej numer w `TrackRequest` po referencji klienta jeszcze przed odbiorem paczki przez kuriera. Wynik może pojawić się z opóźnieniem.
- Zakładamy, że wsparcie DPD może po numerze przesyłki ustalić, czy zamówiono do niej podjazd, także gdy sklep nie otrzymał numeru zlecenia.
- W scenariuszu podstawowym zakładamy, że ze strony statusu konkretnej przesyłki kupujący może przejść do mapy na żywo po podaniu PIN-u u przewoźnika. Mapa jest dostępna podczas końcowego etapu doręczania.
## Przebieg zamówienia

```mermaid
sequenceDiagram
    actor K as Kupujący
    participant B as Sklep internetowy
    participant A as Apteka
    participant P as Operator płatności
    participant D as Przewoźnik
    K->>B: Zatwierdza koszyk i wybór przewoźnika
    B->>B: Zapisuje zamówienie i zlecenie rezerwacji
    B-->>K: Pokazuje „Oczekuje na rezerwację”
    A->>B: Odpytuje API o oczekujące zlecenia
    B-->>A: Zwraca zlecenie rezerwacji z OrderId
    A->>A: Rezerwuje towar w lokalnym systemie
    A->>B: Przekazuje wynik i termin wygaśnięcia rezerwacji
    B-->>K: Pokazuje „Opłać do 13:00” i przycisk „Opłać”
    K->>B: Wybiera „Opłać”
    B->>B: Zapisuje próbę płatności
    B->>P: Rejestruje płatność z identyfikatorem próby
    P-->>B: Zwraca dane rejestracji i adres do przekierowania
    B->>B: Uzupełnia próbę o dane operatora
    B-->>K: Przekierowuje do operatora
    K->>P: Autoryzuje płatność
    P-->>B: Powiadamia o wpłacie
    B->>B: Zapisuje rozliczenie wpłaty i zdarzenie
    B->>B: Po obsłużeniu zdarzenia zapisuje zlecenie realizacji
    A->>B: Odpytuje API o oczekujące zlecenia
    B-->>A: Zwraca zlecenie realizacji
    A->>B: Potwierdza gotowość spakowanego towaru
    B->>D: Tworzy przesyłkę
    D-->>B: Zwraca numer przesyłki
    A->>B: Zatwierdza dostępne okno odbioru
    B->>D: Zamawia odbiór paczki
    D-->>B: Potwierdza przyjęcie zlecenia
    D->>A: Odbiera paczkę
    D-->>B: Przekazuje status odbioru i kolejne etapy dostawy
    K->>B: Sprawdza dostawę w historii zamówienia
    B-->>K: Pokazuje status, numer i link do śledzenia
    K->>D: Otwiera status przesyłki i podaje PIN u przewoźnika
    D-->>K: Pokazuje mapę kuriera podczas doręczania
    D->>K: Doręcza paczkę
    D-->>B: Potwierdza doręczenie
    B-->>K: Pokazuje „Doręczono”
```

## Architektura backendu
W zależności od potrzeb i wymagań systemu architektura to może być modularny monolit lub mikro-serwisy. Dla uproszczenia wybrałem architekturę modularnego monolitu z jasnymi modułami i granicami pomiędzy nimi. Na potrzeby realizacji zadania wytypowałem 3 moduły

| Moduł              | Za co odpowiada                                                                                                                                                                   | Granica z systemem zewnętrznym                                                                                                                                   |
| ------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `OrderModule`      | Jest właścicielem warunków zakupu, stanu procesu i zleceń dla apteki. Koordynuje rezerwację, płatność, przygotowanie paczki, dostawę i anulowanie.                                | Komponent realizacji zamówienia obsługuje API pobierania zleceń i przyjmowania wyników. Apteka zarządza zapasem, egzekwuje blokadę i potwierdza gotowość paczki. |
| `PaymentModule`    | Zapisuje należność do rozliczenia na podstawie kwoty i waluty przekazanych przez zamówienie. Jest właścicielem rejestracji, wpłat i zwrotów. Rozpoznaje duplikaty oraz nadpłaty.  | Adapter operatora rejestruje płatności, weryfikuje powiadomienia i ustala wyniki zwrotów.                                                                        |
| `DeliveryModule` | Tworzy przesyłkę, zleca podjazd w zatwierdzonym oknie i przechowuje ostatni potwierdzony status. Udostępnia status, numer przesyłki i wejście do śledzenia dla danego zamówienia. | Adapter obsługuje zlecenia i statusy. Pozycję kuriera pokazuje strona przewoźnika.                                                                               |
Kierunek połączenia jest decyzją integracyjną. Zlecenia apteczne i ich wyniki pozostają w komponencie realizacji wewnątrz `OrderModule`, ponieważ w podstawowym scenariuszu dotyczą jednego zamówienia i jednej apteki. Osobny `FulfillmentModule` warto rozważyć, jeśli przydzielanie zamówień do placówek, ponowne przydziały i obsługa wyjątków utworzą własny proces z odrębnymi regułami.
### Kiedy modularny monolit, a kiedy mikroserwisy?

Modularny monolit jest uzasadniony, gdy wspólne skalowanie zapewnia wymaganą dostępność, a wspólny cykl wydań odpowiada sposobowi pracy zespołu. Granice modułów porządkują wtedy odpowiedzialność w kodzie. Wydzielenie wybranego modułu jako mikroserwisu warto rozważyć, gdy pojawi się jedna z poniższych potrzeb.

- **Niezależne skalowanie.** Gdy jeden moduł potrzebuje więcej instancji, aby obsłużyć ruch, można zwiększyć liczbę instancji tylko tej usługi.
- **Niezależne wydania.** Jeśli jeden moduł zmienia się znacznie częściej od pozostałych, osobne wdrożenia ograniczają koszt i ryzyko częstego wydawania całej aplikacji.
- **Autonomia zespołów.** Gdy kilka zespołów odpowiada za odrębne obszary, każdy może testować i wdrażać zmiany we własnej usłudze. Zmiany wpływające na kontrakt między usługami nadal wymagają uzgodnienia z jego odbiorcami.
- **Izolacja awarii.** Jeśli apteka zaoferuje odbiór osobisty z płatnością na miejscu, kupujący powinien móc złożyć takie zamówienie również podczas awarii płatności online. Wydzielenie płatności pomaga utrzymać tę możliwość, o ile ścieżka odbioru osobistego działa niezależnie od usługi płatności online.

## OrderModule
#### Zatwierdzenie zakupu
Koszyk nie rezerwuje zapasu. Przy zatwierdzeniu sklep zapisuje pozycje, ilości, ceny po rabatach, koszt dostawy, walutę i przewoźnika pod wspólnym `OrderId`. Jeśli warunki zmieniły się od wyświetlenia podsumowania, kupujący musi zaakceptować nową kwotę. Ochronę przed podwójnym zamówieniem po utracie odpowiedzi można zapewnić przez osobny `IdempotencyKey`, generowany przed wysłaniem żądania i używany ponownie przy jego ponowieniu.

Kwotę liczymy na typie `decimal`. Netto po rabatach zaokrąglamy do dwóch miejsc, od tej podstawy naliczamy podatek, a po jego dodaniu zaokrąglamy brutto. W obu krokach stosujemy `MidpointRounding.AwayFromZero`. Zaakceptowana kwota i waluta obowiązują przy każdej próbie płatności.
#### Rezerwacja
Zamówienie i zlecenie rezerwacji zapisujemy razem. Apteka odpytuje API o własne zlecenia. Pobranie pozostawia zlecenie otwarte do czasu zapisu wyniku. Identyfikator zlecenia rozróżnia operacje, a `OrderId` pozwala aptece odszukać lokalną rezerwację i ponownie wysłać wynik bez kolejnej blokady zapasu. Sprzedaż stacjonarna może działać podczas przerwy w łączności ze sklepem.

Odmowa rezerwacji pozwala wrócić do koszyka z informacją o braku towaru. Potwierdzenie aktywnej blokady udostępnia płatność. Przykładowo przy blokadzie od 12:00 kupujący może rozpocząć lub wznowić płatność do 13:00, a następnie dokończyć ją u operatora do 13:05. Limit i bufor są konfigurowalne. Kolejna próba nie przesuwa żadnego z terminów. Spóźnione potwierdzenie wygasłej rezerwacji nie otwiera płatności.
#### Realizacja i anulowanie
W reakcji na wewnętrzny event `PaymentSettled` moduł sprawdza aktualny stan zamówienia i jednokrotnie zleca aptece realizację. Apteka przekształca aktywną rezerwację w sprzedaż. Jeśli nie odpowiada, zamówienie pozostaje opłacone. Po odzyskaniu łączności apteka sprawdza przydział po `OrderId`. Gdy blokada wygasła, próbuje przydzielić towar ponownie. Podobnie postępuje po wykryciu uszkodzenia podczas pakowania. Potwierdzony brak pełnego zamówienia skutkuje anulowaniem i pełnym zwrotem.

Gdy sklep rozpoczyna anulowanie zamówienia, wstrzymuje kolejne kroki przygotowania i wysyłki paczki. Jeśli wcześniej zlecił przygotowanie lub odbiór, przed zwrotem pieniędzy ustala z apteką lub przewoźnikiem, czy paczka została wydana kurierowi. Zwrot należności można zlecić po potwierdzonym zatrzymaniu wydania albo fizycznym powrocie paczki. 
## PaymentModule

#### Należność i próby płatności
Jedno zamówienie ma jedną należność identyfikowaną przez `order_id`. Przed rejestracją u operatora moduł zapisuje próbę i przekazuje jej identyfikator jako referencję sklepu (`extOrderId` w PayU, `sessionId` w Przelewy24). Indeks unikalny dopuszcza jedną próbę w stanie „Rejestrowana” na zamówienie. Po sukcesie sklep zapisuje dane operatora i dopiero wtedy wydaje link w celu przekierowania użytkownika do płatności. Odrzucenie oznacza próbę nieudaną. Po utracie odpowiedzi i upływie limitu próbę można oznaczyć jako nierozstrzygniętą i rozpocząć nową. Późniejsze potwierdzenie wpłaty dla wcześniejszej próby nadal podlega rozliczeniu.
#### Potwierdzenie wpłaty
Każdy operator ma własny endpoint i adapter. PayU podpisuje treść powiadomienia (`OpenPayu-Signature`), a Przelewy24 wymaga dodatkowo wysłania żądania pod adres `transaction/verify`. Obie integracje przekazują do rozliczenia identyfikatory próby i transakcji, kwotę oraz walutę. 

W aplikacji produkcyjnej dodałbym akceptowalną weryfikację statusu płatności bezpośrednio u dostawcy płatności, w przypadku gdy powrót kupującego do sklepu nastąpił przed otrzymaniem informacji od dostawcy płatności webhookiem. Dodatkowym zabezpieczeniem na innym poziomie, które zagwarantuje rozliczenie wpłat jest proces w tle który cyklicznie sprawdzałby oczekujące płatności w konfigurowalnym interwale i ustalałby statusy tych płatności u dostawcy.

Webhook i synchronizacja zapisują zweryfikowane potwierdzenia do tego samego inboxu. Gdy webhook zweryfikuje autentyczność i zapisze polecenie w bazie, to odpowie sukcesem dla dostawcy płatności. Błąd zapisu umożliwia ponowienie przez operatora. Po udanym zapisie odpowiada za nie worker. Synchronizacja korzysta z osobnego poświadczenia API, więc może odzyskać potwierdzenie również przy błędnej konfiguracji klucza podpisu.

| Przypadek                                                               | Wynik rozliczenia                                                                                                                                   |
| ----------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Pierwsza poprawna wpłata pełnej kwoty                                   | Pod blokadą zamówienia moduł zapisuje wpłatę jako `Settled` i zdarzenie `PaymentSettled` w jednej transakcji.                                       |
| Ponowne potwierdzenie tej samej wpłaty                                  | Przy jednym koncie sprzedawcy na operatora para `(provider, transaction_id)` identyfikuje wpłatę. Zgodne dane kończą obsługę bez kolejnych skutków. |
| Odrębna wpłata z innej próby za opłacone zamówienie                     | Moduł zapisuje `Overpayment` i polecenie pełnego zwrotu tej wpłaty. Realizacja zamówienia trwa dalej.                                               |
| Druga transakcja dla tej samej próby, nieznana próba lub sprzeczne dane | Moduł wstrzymuje rozliczenie i rejestruje przyczynę do wyjaśnienia. Powtórzenie identycznego webhooka nie rozwiąże konfliktu.                       |

Status pośredni nie rozlicza należności. Błędny podpis i nieczytelną treść endpoint potwierdza w przyjętym projekcie kodem `200`, bez księgowania. Dla nieuwierzytelnionego żądania zapisuje tylko metadane. Seria błędów podpisu uruchamia alert.

#### Zwroty
Docelowo handler `ExecuteRefund` uzyskuje blokadę nazwaną po `OrderId`, sprawdza stan zwrotu i oznacza go jako przekazany do realizacji. Zatwierdzenie transakcji zwalnia blokadę. Dopiero wtedy handler wysyła żądanie do operatora. Jeśli w tym czasie inny worker otrzyma polecenie dotyczące tego samego zwrotu, odczyta zapisany stan i wstrzyma ponowną wysyłkę.

## DeliveryModule 

| Etap                 | Działanie i obsługa niepewnego wyniku                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| -------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Utworzenie przesyłki | Po opłaceniu zamówienia i potwierdzeniu gotowości paczki moduł wyszukuje przesyłkę przez endpoint `TrackRequest` po referencji `OrderId`. Jednoznaczne dopasowanie pozwala zapisać numer listu. Przy braku wyniku moduł może utworzyć przesyłkę po atomowym zapisie próby, jeśli nie ma jeszcze numeru ani nierozstrzygniętej próby. Po utracie odpowiedzi ponawia wyszukiwanie. Pusty, błędny lub niejednoznaczny wynik nie uzasadnia utworzenia kolejnej przesyłki ani zamówienia podjazdu. |
| Zamówienie podjazdu  | Apteka zatwierdza dostępne okno odbioru. Przed wysłaniem zlecenia moduł zapisuje próbę, numer klienta DPD, adres i okno. Utrata odpowiedzi oznacza „Do potwierdzenia”. Obsługa wyjaśnia wynik z DPD po numerze przesyłki. Automatyczny i ręczny podjazd są zablokowane do potwierdzenia, że poprzedniego nie przyjęto lub go anulowano. Także po nieprzyjeździe kuriera trzeba sprawdzić poprzednie zlecenie.                                                                                 |
| Odbiór i doręczenie  | Przyjęcie zlecenia podjazdu i fizyczny odbiór to osobne zdarzenia. Sklep pokazuje ostatni potwierdzony status. Spóźnione „W drodze” nie cofa doręczenia. Przy niejasnej kolejności moduł uzgadnia stan z przewoźnikiem.                                                                                                                                                                                                                                                                       |
| Nieudane doręczenie  | Przewoźnik decyduje o kolejnej próbie lub powrocie paczki. Apteka potwierdza fizyczne przyjęcie zwracanej paczki i zatwierdza zwrot pieniędzy. Jeśli status DPD wskazuje powrót, a paczka nie dotarła, apteka wyjaśnia rozbieżność przed zatwierdzeniem zwrotu.                                                                                                                                                                                                                               |

W historii zamówienia kupujący widzi numer, status i link do konkretnej przesyłki. PIN podaje u przewoźnika, który wyświetla i aktualizuje pozycję kuriera. Sklep nie przechowuje PIN-u ani lokalizacji. Przy niedostępnej mapie nadal pokazuje ostatni status. Informacje przewoźnika są dostępne na stronie przewoźnika.

## Istotne decyzje architektoniczne
1. Każda transakcja bazodanowa powinna obejmować tylko tabele jednego modułu. Operacje wymagające zmiany w wielu modułach są koordynowane przez inbox-outbox i komendy
   
2. Na blokadę umożliwiającą synchronizację danych wybrałem blokadę `pg_advisory_xact_lock`, która nie jest związana z żadną tabelą ani rekordem. Tą samą nazwą może serializować operacje na zamówieniu również inny moduł współdzielący bazę.

3. **Kolejność i ponowienia.** Outbox przyjmuje również wiadomości o różnych `message_id` dotyczące tej samej operacji. Worker wybiera najstarszą dostępną według `created_datetime_utc, message_id`. Osobna, indeksowana kolumna `order_id` pozwala sprawdzić kolejkę zamówienia. W krótkiej transakcji worker blokuje wiersz należności i trwale przejmuje najstarszą wiadomość tego zamówienia. Inne zamówienia mogą być przetwarzane równolegle. Przy błędzie worker zachowuje identyfikator wiadomości i zapisuje próbę oraz przyczynę. Nierozstrzygnięta wiadomość blokuje kolejne dla tego zamówienia, również po wyczerpaniu limitu prób i przekazaniu sprawy obsłudze.
   
4. **Potwierdzenie odbiorcy.** Handler w swojej transakcji sprawdza identyfikator wiadomości oraz aktualny stan biznesowy. Dzięki temu nawet dwa różne komunikaty o tej samej wpłacie powodują tylko jedno zlecenie realizacji. Zapis wyniku, identyfikatora zdarzenia i dalszego zlecenia jest atomowy. Dopiero po sukcesie odbiorcy worker usuwa wiadomość po `message_id`. Utrata potwierdzenia umożliwia bezpieczne ponowienie. Status zamówienia, rozliczenia i dostawy pokazujemy osobno, ponieważ moduły aktualizują je w różnym czasie.
   
5. **Dostęp i diagnostyka.** Sklep sprawdza dostęp kupującego do zamówienia i śledzenia, a apteki do zleceń własnej placówki. Dane wysyłane przewoźnikowi ogranicza do potrzeb dostawy. Dane odbiorcy podlegają ograniczeniom dostępu i retencji. Logi wiążemy przez identyfikatory zamówienia i zlecenia. Monitoring obejmuje wiek wiadomości, opłacone zamówienia bez potwierdzenia realizacji oraz nierozstrzygnięte zwroty i podjazdy. Dla każdej apteki osobno mierzymy czas od ostatniego odpytania i wiek najstarszego zlecenia bez wyniku. Pozwala to odróżnić utratę łączności od zastoju mimo działającego połączenia.

## Pytania na które nie robiłem założeń
W tej sekcji umieściłem dodatkowe aspekty, które przyszły mi do głowy, ale nie robiłem już na nie założeń ponieważ jest to decyzja biznesowa.
1. Scenariusz podstawowy udostępnia płatność po potwierdzeniu rezerwacji. Jeśli apteka nie odpowie, do wyboru pozostają dwa warianty:
	1. **Zakup warunkowy.** Sklep umożliwia rozpoczęcie płatności bez potwierdzenia rezerwacji, ale uprzednio informuje kupującego, że dostępność produktu nie została potwierdzona. Po opłaceniu zamówienie oczekuje na potwierdzenie z apteki. Jeśli apteka potwierdzi brak towaru, sklep anuluje zamówienie i zleca pełny zwrot.
	2. **Anulowanie po upływie limitu.** Zamówienie oczekuje na potwierdzenie rezerwacji, a płatność jest w tym czasie niedostępna. Jeśli potwierdzenie nie nadejdzie w ciągu X czasu, sklep anuluje zamówienie i informuje kupującego. Jeśli apteka zdążyła założyć blokadę, sklep zleca jej zwolnienie po otrzymaniu spóźnionego potwierdzenia.

Do uzgodnienia pozostają wybór wariantu, limit oczekiwania na rezerwację oraz maksymalny czas oczekiwania na odpowiedź apteki po zakupie warunkowym.

## Zakres próbki .NET

Wybrany fragment obejmuje webhook PayU i zapis zweryfikowanej wpłaty za istniejące zamówienie w granicach `PaymentModule`. Pokazuje, jak sprawdzić podpis powiadomienia, przełożyć model operatora na pojęcia rozliczenia, dobrać odpowiedzi do mechanizmu ponowień operatora, a przy równoczesnych powiadomieniach raz rozliczyć należność i atomowo zapisać zdarzenie w outboxie, a dla nadmiarowej wpłaty zapisać jeden rekord zwrotu i odpowiadające mu polecenie w outboksie. Próbka upraszcza obsługę nadpłaty: rekord oczekującego zwrotu powstaje w transakcji rozliczenia, a `ExecuteRefund` wskazuje go przez `refundId`. W rozwiązaniu docelowym rozliczenie zapisuje tylko polecenie zwrotu, a rekord zwrotu tworzy jego handler. Próbka zaczyna się od już ustalonej należności i kończy na trwałym zapisie w lokalnym PostgreSQL uruchamianym przez Docker Compose. Kalkulacja ceny, webhook Przelewy24, ścieżka zapasowa z zapytaniem o status, tabela spraw do wyjaśnienia, inbox powiadomień z własnymi ponowieniami, przetwarzanie outboksu przez worker, aktualizacja zamówienia, wykonanie zwrotu, rezerwacja towaru, dostawa i frontend pozostają poza próbką.
### Decyzje i uproszczenia w próbce kodu
1. Rozliczenie płatności w ścieżce synchronicznej. Wykonuje je endpoint. Zajęta blokada skutkuje odpowiedzią `503`, a błąd zapisu odpowiedzią `500`, dzięki czemu PayU może ponowić powiadomienie. Pokazuje sposób weryfikacji autentyczności requestu z PayU
   Wariant produkcyjny: Inbox pattern
   Po przyjęciu żądania i weryfikacji autentyczności zgodnie z sugerowanym sposobem zlecenie rozliczenia zostałoby zlecone procesowi asynchronicznemu, webhook endpoint służyłby tylko do weryfikacji i zlecenia zadania. Dla przykładu Przelewy24 poza weryfikacją autentyczności przy użyciu weryfikacji hashy oczekuje dodatkowego requestu potwierdzającego odebranie. Można tutaj pomyśleć o zastosowaniu wzorca strategii.
   
2. Próbka loguje sprawy do wyjaśnienia jako ostrzeżenia. Wliczając w to błędny podpis i nieczytelną treść. Na tego typu żądania odpowiada statusem 200, ale nie zawiera tabeli spraw do wyjaśnienia ani synchronizacji statusów w tle
   Wariant produkcyjny: Dedykowana tabela z przypadkami błędnymi w celach weryfikacji, oraz background worker, który okresowo sprawdzałby w PayU i Przelewy24 status transakcji które od dłuższego czasu wiszą w statusie PENDING (czas oczywiście konfigurowalny)
   
3. Uproszczenie tabeli `outbox_messages` - zdecydowałem się utworzyć tylko kolumny które obecna próbka zapisuje, ponieważ `Worker` nie jest w zakresie
   Wariant produkcyjny: dodatkowo tabela miałaby liczbę prób obsługi, kiedy wystąpił ostatni błąd i jaki to był błąd. Po kilku błędnych próbach (ilość konfigurowalna) wiadomość zostałaby przeniesiona do tabeli memoriałowej w celach analizy. 
   
4. Warstwa HTTP próbki korzysta z kontrolerów ASP.NET Core MVC. Wybieramy je ze względu na czytelność i łatwość grupowania akcji według obszarów, np. osobnego kontrolera webhooka dla każdego operatora. Trasa, kontrakt HTTP i mapowanie wyniku przypadku użycia są widoczne w kontrolerze. Minimal API jest alternatywą, jeśli priorytetem stanie się ograniczenie narzutu obsługi żądań lub publikacja z Native AOT. Jednak nie widzę uzasadnienia dla którego API miałoby sens publikować w trybie AOT.
   
5. Kontrakty lokalnej transakcji (`ITransactionManager`, `ITransaction`) i blokad nazwanych (`IDbLockProvider`, `LockId`) są wspólne dla modułów. Repozytoria i blokady przyjmują transakcję jawnie jako parametr, więc w kodzie przypadku użycia widać, które operacje należą do jednej transakcji. W próbce kontrakty leżą w projekcie `PaymentSample.Core.Payments`, w przestrzeniach `Transactions` i `Locks`. Docelowo powinny trafić do projektu wspólnego dla modułów, co wykracza poza zakres próbki.
   
6. Strukturę schematu `payment` przygotowuje przed startem API osobny program .NET uruchamiający wersjonowane skrypty SQL przez DbUp. Dzięki temu lokalne uruchomienie i testy integracyjne korzystają z tych samych migracji. Przykładowe dane ładuje się jawnie po przygotowaniu struktury.
