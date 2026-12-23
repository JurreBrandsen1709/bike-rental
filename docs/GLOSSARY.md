# Glossary

Use these words in code, tests, endpoints and docs. One concept, one word.

| Term | Meaning | In code |
|---|---|---|
| Member | A person registered to rent bikes. | `Member`, `/members` |
| Bike | A bike with a code like `B-004`. It's docked at a station or out on a rental. | `Bike`, `/bikes` |
| Station | A place where bikes are docked. Members start and return rentals at a station. | `Station`, `/stations` |
| Rental | One member using one bike, from start to return. Has a start, an end, a price and maybe a late fee. | `Rental`, `/rentals` |
| Return | Ending a rental by docking the bike at a station. | `Rental.Return`, `/rentals/{id}/return` |
| Late fee | Extra amount for a rental longer than 24 hours. Kept apart from the price. | `Rental.LateFee` |
| Tariff | The price per hour, charged per started minute. | `Tariff` |

## Words we don't use

| Don't write | Write instead | Why |
|---|---|---|
| Booking | Rental | A rental starts when the bike leaves the station; there's no booking ahead of time. |
| Reservation | Rental | Same reason. Reserving a bike isn't a feature. |
| Customer | Member | Only registered members can rent. |
| User (for a member) | Member | "User" is ambiguous with login accounts. |
| Checkout | Start a rental | "Checkout" suggests a shop payment. |
