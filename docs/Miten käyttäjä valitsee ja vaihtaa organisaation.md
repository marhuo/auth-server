# Miten käyttäjä valitsee ja vaihtaa organisaation

Nov 11, 2026 · @Marko

Käyttäjä voi kuulua useaan organisaatioon (yritykseen), ja jokainen kirjautuminen on sidottu yhteen niistä. Tuotesovellus näyttää käyttäjän yritykset valikossa, ja yritystä vaihdettaessa auth server antaa uuden tokenin valitulle yritykselle.

Osat ovat kolme:

- **Auth server** tietää, mihin organisaatioihin käyttäjä kuuluu, ja antaa tokenin.
- **Tuotesovellus** (React) näyttää valikon ja pyytää uuden tokenin vaihdon yhteydessä.
- **Selain** pitää kirjautuneen käyttäjän ja tokenin muistissa.

## 1. Kirjautuminen

Kun käyttäjä kirjautuu, tuotesovellus ohjaa hänet auth serverille (`signinRedirect`). Auth server antaa takaisin access tokenin ja ID tokenin. Access token sisältää muun muassa:

- `sub`: käyttäjän id
- `client_id`: tuotesovelluksen client
- `org_id`: se yritys, jonka käyttäjä on tällä hetkellä valinnut

Sovellus lukee `org_id`:n tokenista (`decodeJwt`) ja tietää siitä, mikä yritys valikossa on valittuna.

## 2. Organisaatiolista

Valikon lista tulee auth serverin `/connect/userinfo`-päätepisteestä. Sovellus saa sen osana käyttäjän profiilia (`user.profile.organizations`). Päätepiste tekee näin:

1. Lukee tokenista käyttäjän id:n (`sub`) ja clientin (`client_id`).
2. Hakee clientin resource serverin eli tuotesovelluksen.
3. Hakee ne organisaatiot, joissa käyttäjällä on rooli tässä tuotesovelluksessa (`GetUserOrganizationsAsync`). Vain aktiiviset organisaatiot tulevat mukaan.
4. Palauttaa ne listana, jossa on kunkin yrityksen `id` ja `name`.

## 3. Yrityksen vaihto

Kun käyttäjä valitsee valikosta toisen yrityksen, `OrganizationSelect` kutsuu:

```ts
auth.signinRedirect({ extraQueryParams: { organization: organizationId } })
```

Selain menee auth serverille, joka tunnistaa käyttäjän ja antaa uuden tokenin, jonka `org_id` on valittu yritys. Sovellus palaa takaisin uudella tokenilla, ja valikossa näkyy uusi yritys.

Vaihto tehdään vain, jos `organizationId` on eri kuin nykyinen, joten turhia siirtymiä ei tule.

## Mistä lista tulee

Lista ei ole erillinen tieto, vaan se johdetaan käyttäjän rooleista. Jokaisella roolirivillä on käyttäjä, rooli ja organisaatio. Kun käyttäjä kutsutaan yritykseen (`/api/user/invite`), hänelle lisätään rooli kyseiseen organisaatioon, ja yritys ilmestyy hänen listalleen.

Siksi käyttäjä, joka on kutsuttu kahteen yritykseen, näkee valikossa kaksi yritystä. Käyttäjä, jolta rooli poistetaan yrityksestä, ei näe sitä enää.

## Yhteenveto

1. Käyttäjä kirjautuu, ja token kertoo nykyisen yrityksen (`org_id`).
2. Sovellus hakee yritysten listan `/connect/userinfo`-päätepisteestä.
3. Valikon valinta kutsuu `signinRedirect` uudelleen parametrilla `organization`, ja auth server antaa uuden tokenin valitulle yritykselle.
4. Lista syntyy käyttäjän rooleista: kutsu lisää yrityksen listalle, roolin poisto poistaa sen.

## 4. Vaihto refresh tokenilla (ilman käyntiä auth serverillä)

Kohdan 3 tapa ohjaa selaimen auth serverille. Jos auth serverin kirjautuminen (eväste) on vanhentunut, käyttäjältä kysytään kirjautuminen uudelleen, vaikka hän käyttää tuotetta päivittäin. Siksi tuotteen palvelin voi vaihtaa yrityksen myös refresh tokenilla (29.11.2026):

```
POST /connect/token
grant_type=refresh_token
refresh_token=<nykyinen refresh token>
organization=<valitun yrityksen id>
```

- Auth server tarkistaa, että käyttäjällä on rooli valitussa yrityksessä tuotteessa ja ettei yritystä ole jäädytetty. Se antaa uudet tokenit, joissa on valitun yrityksen `org_id` ja roolit.
- Jos vaihto ei ole sallittu, vastaus on `invalid_grant`, ja nykyinen refresh token pysyy käytettävänä.
- Selain ei käy auth serverillä, joten kirjautumista ei kysytä.
- Tuote tarvitsee refresh tokenin: se pyytää kirjautuessaan scopen `offline_access`.
- Auth0 vaatii vaihtoon käynnin auth serverillä, Slack ei.

`demos/RazorPagesDemo` vaihtaa näin (`AccountController.SwitchOrganization`). Jos refresh tokenia ei ole tai auth server kieltäytyy, demo käyttää kohdan 3 tapaa.
