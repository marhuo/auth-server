# Kehitysehdotukset

Asioita, joita ei ole vielä tehty. Aihekohtaiset ehdotukset ovat myös omissa dokumenteissaan:

- [Domainin vahvistus](domainin-vahvistus.md#7-kehitysehdotukset)

## Sähköpostin lähetys

Sähköpostit (kirjautumiskoodi, kutsu) vain kirjoitetaan lokiin (`LoggingUserEmailSender`). Tarvitaan oikea lähetyspalvelu, joka toteuttaa `IUserEmailSender`-rajapinnan. Viestipohjat ovat valmiina, ks. [sähköpostiviestit](sahkopostiviestit.md).