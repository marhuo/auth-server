# Kehitysehdotukset

Asioita, joita ei ole vielä tehty. Aihekohtaiset ehdotukset ovat myös omissa dokumenteissaan:

- [Miten käyttäjä valitsee ja vaihtaa tenantin](Miten%20käyttäjä%20valitsee%20ja%20vaihtaa%20tenantin.md#kehitysehdotukset)
- [Domainin vahvistus](domainin-vahvistus.md#7-kehitysehdotukset)

## Sähköpostin lähetys

Sähköpostit (kirjautumiskoodi, kutsu) vain kirjoitetaan lokiin (`LoggingUserEmailSender`). Tarvitaan oikea lähetyspalvelu, joka toteuttaa `IUserEmailSender`-rajapinnan. Viestipohjat ovat valmiina, ks. [sähköpostiviestit](sahkopostiviestit.md).

## id_token_hint uloskirjautumisessa

Uloskirjautuminen (`/connect/logout`) tunnistaa tuotteen vain `client_id`-parametrista, ja paluuosoite tarkistetaan sen clientin osoitteista. OpenID Connect -standardin mukaan tuote voi lähettää myös `id_token_hint`-parametrin (käyttäjän ID token), josta auth server saa clientin ja käyttäjän. Monet kirjastot lähettävät sen oletuksena.
