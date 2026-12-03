# SaaS-sovelluksen myynti netissä: rekisteröityminen, roolit ja kutsut

*Muistiinpanot suunnittelukeskustelusta 19.11.2026. Mitään ei ole vielä toteutettu.*

Nämä muistiinpanot korvaavat aiemman yhteenvedon ne kohdat, jotka ovat ristiriidassa tämän kanssa. Erityisesti `organization_admin`-rooli, domainit ja `JoinPolicy` hylättiin (ks. "Hylätyt ajatukset").

---

## 1. Perusperiaate

1. **Autentikointipalvelin** vastaa kysymykseen: *kuka olet ja mihin organisaatioihin kuulut?*
2. **Tuote** (resurssipalvelin, esim. abc) vastaa kysymykseen: *onko tällä organisaatiolla maksettu tilaus, ja mitä roolit tarkoittavat?*
3. **Stripe** ottaa rahat ja ilmoittaa tuotteelle webhookilla, kun maksu on tehty.

**Autentikointipalvelimelle kaikki tuotteiden roolit ovat samanarvoisia.** Vain tuote antaa niille merkityksen. Autentikointipalvelin ymmärtää vain omat roolinsa (`auth_server_admin`, `org_id = null`), jotka ovat palvelimen oman ylläpidon rooleja.

Auth0, Okta ja Atlassian toimivat samoin. Niillä on erityisrooleja vain oman palvelunsa hallintaan, ei asiakkaan sovellusten rooleille.

## 2. Tarvittavat sovellukset

Alussa riittää kaksi:

| Sovellus | Tekee |
|---|---|
| Autentikointipalvelin | Tunnuksen luonti, kirjautuminen, organisaatiot ja roolit tuotteen pyynnöstä |
| Tuote (abc) | Itse sovellus, työtilan luonti, kutsut, laskutussivu, Stripe |

Kotisivu (markkinointi) ja Stripe (ulkoinen palvelu) tarvitaan myös, mutta ne eivät ole omia sovelluksia.

**Yhteinen hallintaportaali** on vasta myöhempi vaihe, kun tuotteita on useita (vrt. `admin.atlassian.com`). Silloin työtilan luonti, kutsut ja laskutus siirretään tuotteesta portaaliin. Portaali on yksi resurssipalvelin muiden joukossa, ja sillä on omat roolinsa. Autentikointipalvelimeen ei tarvitse koskea.

Vertailu Atlassianiin:

| Atlassian | Tämä järjestelmä |
|---|---|
| `id.atlassian.com` (vain identiteetti) | Autentikointipalvelin |
| `admin.atlassian.com` (organisaatiot, kutsut, laskutus) | Alussa tuote itse, myöhemmin oma hallintaportaali |
| Jira, Confluence | abc, xyz |

## 3. Rekisteröityminen jaetaan kahteen osaan

| Vaihe | Mitä | Missä | Miksi |
|---|---|---|---|
| 1. Tunnuksen luonti | Sähköposti, vahvistuskoodi, salasana | Autentikointipalvelin | Identiteetti. Tuote ei koskaan käsittele salasanoja. |
| 2. Työtilan luonti | Yrityksen nimi, organisaatio, admin-rooli | Tuote | Vain tuote tietää, mikä sen rooleista on admin. |

### Kulku esimerkin kautta

1. **Liisa painaa kotisivulla "Kokeile".** Linkki vie abc:hen, ja abc ohjaa autentikointipalvelimelle lisätiedolla `prompt=create` (näytä rekisteröitymissivu kirjautumisen sijaan).
2. **Liisa luo tunnuksen autentikointipalvelimella:** sähköposti, koodi sähköpostista ja salasana. Autentikointipalvelin luo **pelkän käyttäjän**, ei organisaatiota eikä rooleja.
3. **Liisa palaa abc:hen kirjautuneena.** abc näkee, ettei Liisa kuulu yhteenkään organisaatioon, ja kysyy yrityksen tai tiimin nimen.
4. **Liisa kirjoittaa "Liisan Leipomo".** abc:n palvelin kutsuu nykyistä `POST api/organization` -rajapintaa (`Name`, `AdminEmail`, `AdminRoleNames = [abc_admin]`). abc kertoo itse, mikä sen rooleista on admin.
5. **Liisa on omassa työtilassaan.** Kirjautumistiedoissa ei vielä ole uutta organisaatiota, joten abc ohjaa Liisan uudelleen autentikointipalvelimen kautta. Salasanaa ei kysytä, koska Liisa on jo kirjautunut.

Jos Liisalla on jo tunnus, vaihe 2 on pelkkä kirjautuminen, ja hän voi luoda uuden työtilan.

### Miksi näin

- Mitään ei luoda ennen kuin sähköposti on vahvistettu. Kukaan ei voi luoda käyttäjää toisen sähköpostilla.
- Organisaatioiden määrää ei ole rajattu, joten kukaan ei voi estää toista luomasta omaa työtilaansa.
- Jokaisen uuden tuotteen rekisteröinti toimii samalla tavalla ilman lisätyötä autentikointipalvelimeen.

### Vaihtoehto: koko rekisteröinti tuotteessa

Toimisi jo nykyisellä koodilla: abc:n lomake (sähköposti + yrityksen nimi) → `POST api/organization` → käyttäjä asettaa salasanan kutsulinkillä.

Ei suositella, koska:
- kuka tahansa voi luoda organisaation toisen sähköpostilla ennen vahvistusta
- olemassa oleva käyttäjä saa roolit hiljaa ilman sähköpostia (nykyinen kutsun toiminta)
- jokainen tuote joutuu suojaamaan lomakkeensa roskarekisteröinneiltä itse

Kelpaa kuitenkin demoon tai kokeiluun, koska muutoksia ei tarvita.

## 4. Tuotteen ylläpitäjät, jotka eivät kuulu asiakkaan organisaatioon

Esimerkiksi abc:n tukihenkilöt. **Uutta roolityyppiä ei tarvita**, eikä `organization_id = null` -säännön merkitys muutu.

Oma yritys on yksi organisaatio muiden joukossa. Tukihenkilöt ovat sen jäseniä tuoteroolilla (esim. `abc_support`), ja abc päättää, mitä rooli saa tehdä.

## 5. Kutsut: nykyinen ongelma ja ratkaisu

**Nykytila** (`UserService.InviteAsync`): kutsu ei ole erillinen tieto, vaan se lisää roolit heti. Sähköposti (salasanalinkki) lähtee vain, jos käyttäjällä ei ole salasanaa. Siksi:
- kutsua ei voi perua eikä korjata, koska ei ole mitään odottavaa asiaa
- olemassa oleva käyttäjä ei saa sähköpostia, vaan saa vain uudet roolit

**Ratkaisu** (sama kuin Auth0:n Organization invitations): kutsu omaksi tiedokseen.

- Tiedot: sähköposti, organisaatio, roolit, tila (odottaa, hyväksytty, peruttu), vanhenemisaika
- Roolit annetaan vasta, kun kutsu hyväksytään
- Kutsun voi perua ja lähettää uudelleen, ja väärät roolit voi korjata ennen hyväksyntää
- Olemassa olevalle käyttäjälle lähtee sähköposti "liity organisaatioon X"

## 6. Osto (ennallaan aiemmasta yhteenvedosta)

1. Käyttäjä avaa abc:ssä Laskutus-sivun. Osta-napin näkee vain se, jolla on ostovaltuus, ja sen päättää abc omien rooliensa perusteella.
2. abc:n palvelin luo Stripe Checkout Sessionin ja lisää mukaan `metadata: { org_id, app }`.
3. Käyttäjä maksaa Stripen sivulla. Yrityksen nimi ja ALV-tunnus kysytään tässä.
4. Stripe lähettää webhookin. abc tallentaa omaan kantaansa `Subscription(OrganizationId, Status)`.
5. Kuukausiveloitus, peruutus ja korttimuutokset hoituvat Stripen kautta (webhookit, asiakasportaali).

Autentikointipalvelin ei tiedä maksuista mitään.

## 7. Hylätyt ajatukset

| Ajatus | Miksi hylättiin |
|---|---|
| `organization_admin`-rooli autentikointipalvelimelle | Rikkoisi periaatteen. Tuote kertoo admin-roolin itse `POST api/organization` -kutsussa. |
| `resource_server_admin`-rooli (`organization_id = null`) | Tarpeeton. Oma yritys on organisaatio, ja tukihenkilöt saavat sen sisällä tuoteroolin. |
| Domainit, `OrganizationDomain`, `JoinPolicy`, `JoinRequest` | Lisäominaisuus isoille yrityksille, ei tarvita myyntiin. Voidaan lisätä myöhemmin rikkomatta mitään. Kutsut riittävät. |
| Organisaation luonti autentikointipalvelimen rekisteröitymisessä | Autentikointipalvelimen pitäisi tietää, mikä rooli on admin. |
| Osto ennen rekisteröitymistä | Ostajaa ei voi liittää luotettavasti oikeaan organisaatioon. |

## 8. Tehtävät autentikointipalvelimeen (kun aikaa on)

- [ ] Kutsu omaksi tiedokseen: peruminen, uudelleenlähetys, sähköposti myös olemassa olevalle käyttäjälle
- [ ] Rekisteröitymissivu: `prompt=create`, sähköpostin vahvistuskoodi ennen käyttäjän luontia, salasana
- [ ] Kirjautuminen käyttäjälle, jolla ei vielä ole yhtään organisaatiota (tuotteen onboarding tarvitsee tämän)
- [ ] Kirjautumistietojen päivitys, kun tuote on juuri luonut uuden organisaation (vaihe 5)
- [ ] Google-kirjautuminen: suunnitelma [google-kirjautuminen.md](google-kirjautuminen.md)

## 9. Seuraava askel: demotuote "Razor Pages demo"

Abstrakti keskustelu ei ole selventänyt asiaa, joten logiikka tehdään näkyväksi demolla (`demos/`-kansioon).

- Yksi ASP.NET Core -projekti, Razor Pages (ei Reactia). Kirjautuminen OIDC:llä tähän autentikointipalvelimeen.
- Oma pieni kanta: `Subscription (OrganizationId, Status)`.
- Sivut: Etusivu (Kokeile / Kirjaudu), Aloitus (yrityksen nimi → `POST api/organization`, rooli `razor_pages_demo_organization_admin`), Sovellus (organisaation nimi, oma rooli, tilauksen tila), Laskutus (Osta vain adminille), Käyttäjät (kutsu roolilla `razor_pages_demo_user`).

Vaiheet:
1. Ilman Stripeä: Osta merkitsee tilauksen suoraan maksetuksi. Rekisteröitymisen tilalla Liisan tunnus luodaan nykyisellä kutsulla. Ei muutoksia autentikointipalvelimeen.
2. Stripen testitila: oikea maksusivu testikortilla `4242 4242 4242 4242`, webhook merkitsee tilauksen maksetuksi. Vaatii ilmaisen Stripe-tilin testiavaimin.
3. Rekisteröityminen, kun autentikointipalvelimessa on rekisteröitymissivu.

## 10. Päätös: tuotteen client autentikointipalvelinta varten (19.11.2026)

Clientin resurssipalvelin tarkoittaa aina **kohdetta**, jota client käyttää. Clientilla on vain kohteensa scopet (ja kirjautumisscopet), joten access tokenissa on aina yksi audience.

- Kun resurssipalvelin luodaan, autentikointipalvelin luo samalla sille clientin autentikointipalvelimen API:n (`Controllers/Api/`) kutsumista varten: kone-client, kohde `auth-server`, scope `auth_server:api`.
- Resurssipalvelimeen ei tallenneta tietoa clientista. Client ei siis kerro, minkä tuotteen client se on.
- `Api/`-rajapinta saa antaa minkä tahansa tuotteen rooleja, mutta ei koskaan autentikointipalvelimen rooleja. **On kutsujan vastuulla antaa oikea rooli** (esim. Razor Pages -demo antaa `razor_pages_demo_organization_admin`). Kaikki tuotteet ovat omia, joten niiden ei tarvitse suojautua toisiltaan.

Toteutettu 19.11.2026: resurssipalvelimen luonti luo clientin `<audience>-backend` (admin antaa salaisuuden luontilomakkeessa), `Api/`-rajapinta hyväksyy minkä tahansa tuotteen roolit nimellä, ja Razor Pages -demon client on `razor-pages-demo-backend`, jonka kohde on `auth-server`.

## 11. Päätös: yrityksen domain ja plus-osoitteet (22.11.2026)

Kumpikaan ei ole tietoturvaongelma: sähköposti on aina vahvistettu, joten tunnuksen luoja omistaa osoitteen. Molemmat ovat liiketoimintakysymyksiä. **Ei muutoksia nyt.**

**Yrityksen domain.** Kun Acmella on jo organisaatio ja `ville@acme.com` painaa "Kokeile ilmaiseksi", hän saa oman erillisen organisaation eikä päädy Acmen organisaatioon. Tämä hyväksytään, ja Slack, Notion ja Atlassian toimivat oletuksena samoin. Haittana on, että isolle asiakkaalle voi syntyä organisaatioita, joista sen ylläpitäjä ei tiedä.

- Myöhemmin: asiakkaan ylläpitäjä vahvistaa domainin (DNS-tietue, ks. [domainin-vahvistus.md](domainin-vahvistus.md)). Sen jälkeen `@acme.com`-käyttäjälle näytetään organisaation luonnin sijaan "Liity Acmeen" tai "Pyydä pääsyä". Tämä on yritysominaisuus, jota ei tarvita alussa.
- Tarkistus kuuluu kohtaan "Luo organisaatio" (tuote tai `POST api/organization`), ei rekisteröitymiseen.

**Gmailin plus-osoitteet.** `jaana@gmail.com`, `jaana+1@gmail.com` ja `j.a.a.n.a@gmail.com` ovat sama postilaatikko, joten yksi ihminen voi luoda useita tunnuksia ja kokeiluja. Kirjautumissähköpostia **ei normalisoida**:

- Säännöt riippuvat palveluntarjoajasta (Gmail ohittaa pisteet, Outlook ei), ja arvaus voisi yhdistää kaksi eri ihmistä samaksi käyttäjäksi.
- Auth0, Okta ja Microsoft eivät normalisoi plus-osoitteita.
- Plus-osoitteita käytetään laillisesti (testaus, roskapostin suodatus).

**Miksi plus-merkkiä ei estetä tuotannossakaan:** esto ei estä useita tunnuksia. Uuden Gmail-tilin luominen vie pari minuuttia, kertakäyttöisiä sähköpostipalveluja on tuhansia, ja omalla domainilla voi luoda rajattomasti osoitteita. Esto pysäyttäisi vain laiskimmat, mutta haittaisi plus-osoitteiden laillisia käyttäjiä.

Muut palvelut eivät yritä estää tunnuksia, vaan rajoittavat sitä, **mitä uudesta tunnuksesta saa**. Tunnus itsessään on vaaraton, ja väärinkäyttö kohdistuu ilmaiseen etuun:

| Etu | Tyypillinen suojaus |
|---|---|
| Ilmainen kokeilu | Kokeiluun vaaditaan maksukortti. Stripe tunnistaa saman kortin (*card fingerprint*), vaikka tunnus olisi eri. |
| Ilmaiset krediitit tai suositusbonus | Puhelinnumeron vahvistus, kortti tai käsintarkistus |
| Roskapostitus tai botit | Rekisteröitymisten rajoitus IP:n mukaan, CAPTCHA, kertakäyttöosoitteiden estolista |

Tässä järjestelmässä ainoa etu on ilmainen kokeilu, joten väärinkäyttö ratkaistaan tuotteessa kokeilun ehdoilla (ks. avoin kysymys kokeilujaksosta, osio 13). Jos kokeiluun vaaditaan kortti, plus-tunnuksista ei ole hyötyä. Tarvittaessa tuote voi myös tallentaa erillisen kanonisen osoitteen, jota käytetään vain kokeilujen rajoittamiseen. Kirjautuminen ei muutu.

Auth serverissä on jo IP-rajoitus: rekisteröityminen ja "Unohtunut salasana" saavat kumpikin lähettää enintään 10 sähköpostia samasta IP-osoitteesta 15 minuutissa (`RateLimitSetup`).

## 12. Kierrätetty sähköpostiosoite (23.11.2026)

**Ratkaisu (23.11.2026):** `taken_emails` poistettiin. Sähköposti on uniikki vain nykyisten käyttäjien kesken. Kun yritys antaa lähteneen työntekijän osoitteen uudelle, auth serverin ylläpitäjä vaihtaa ensin lähteneen käyttäjän osoitteen admin-UI:ssa (esim. `matti.vanha@yritys.fi`). Sen jälkeen uusi työntekijä kutsutaan alkuperäisellä osoitteella, ja hän saa uuden käyttäjän. Varaus ei olisi estänyt postilaatikon siirtymistä uudelle ihmiselle, joten sillä ei ollut todellista hyötyä. Lokit ja tuotteet tunnistavat käyttäjän id:llä (`sub`), eivät sähköpostilla.

Alla alkuperäinen ongelman kuvaus.

Yritykset antavat lähteneen työntekijän osoitteen joskus uudelle työntekijälle. Nykyinen auth server antaa silloin uudelle työntekijälle **edellisen haltijan käyttäjän**:

1. Matti lähtee. Ylläpitäjä poistaa häneltä roolit, mutta käyttäjä `matti@yritys.fi` jää kantaan (käyttäjiä ei poisteta).
2. Uusi työntekijä saa osoitteen `matti@yritys.fi`.
3. Ylläpitäjä kutsuu hänet. Käyttäjä on jo olemassa, joten kutsu vain lisää roolit Matin käyttäjälle (`UserService.InviteAsync`).
4. Uusi työntekijä vaihtaa salasanan "Unohtunut salasana" -toiminnolla ja saa Matin käyttäjän: Matin muut organisaatiot, historian ja myöhemmin myös Google-yhdistyksen.

Lisäksi `taken_emails` varasi jokaisen osoitteen ikuisesti alkuperäiselle käyttäjälle, joten osoitetta ei voinut vapauttaa uudelle käyttäjälle (poistettu, ks. ratkaisu yllä).

Ongelma on olemassa jo salasanoilla, ei vain Google-kirjautumisessa. Se kannattaa ratkaista ennen Google-kirjautumista.

**Miten Slack toimii:** käyttäjä deaktivoidaan, ei poisteta. Saman osoitteen saa uudelleen käyttöön, kun ylläpitäjä vaihtaa ensin deaktivoidun käyttäjän osoitteen (esim. `matti-old@yritys.fi`). Uusi työntekijä saa aina uuden käyttäjän.

**Vaihtoehdot:**

- Ylläpitäjä voi vaihtaa lähteneen käyttäjän osoitteen ja vapauttaa alkuperäisen osoitteen uudelle käyttäjälle (Slackin malli). Vaatii muutoksen `taken_emails`-sääntöön.
- Kutsu olemassa olevalle käyttäjälle, jolla ei ole yhtään roolia missään, varoittaa ylläpitäjää: "Tällä osoitteella on vanha käyttäjä."

Atlassianin pitkän aikavälin ratkaisu on domainin vahvistus: yritys todistaa omistavansa domainin ja saa hallita sen käyttäjiä ("managed accounts"). Ks. [domainin-vahvistus.md](domainin-vahvistus.md). Siihen asti auth serverin ylläpitäjä voi tarvittaessa vapauttaa osoitteen käsin.

Google-kirjautuminen ei pahenna ongelmaa, kun käyttäjä tunnistetaan `sub`:lla: uudella haltijalla on oma Google-tili ja eri `sub` (ks. [google-kirjautuminen.md](google-kirjautuminen.md)).

## 13. Avoimet kysymykset

- Ostovaltuus: riittääkö tuotteen admin-rooli (`abc_admin`), vai tarvitaanko erillinen tuoterooli?
- Kokeilujakso: ilman korttia (oma logiikka) vai Stripen trial kortin kanssa?
- Stripe vai Paddle (ALV-vastuu)?
- Kirjautumisen osoite: aliverkkotunnus (`login.yritys.fi`) vai sama domain reitittimellä?
