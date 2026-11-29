# Kehitysehdotukset

Asioita, joita ei ole vielä tehty. Aihekohtaiset ehdotukset ovat myös omissa dokumenteissaan:

- [Miten käyttäjä valitsee ja vaihtaa tenantin](Miten%20käyttäjä%20valitsee%20ja%20vaihtaa%20tenantin.md#kehitysehdotukset)
- [Domainin vahvistus](domainin-vahvistus.md#7-kehitysehdotukset)

## Kirjautumissivujen lokalisointi

Auth serverin Razor-sivut (`Login`, `SelectTenant`, `AccessDenied`, `Logout`, `ExternalLogin`) ovat vain suomeksi. Tekstit on kirjoitettu suoraan sivuille.

Ehdotus: sivujen kieli valitaan selaimen `Accept-Language`-otsakkeesta samalla tavalla kuin kirjautumiskoodin sähköpostissa (suomi tai englanti, oletus suomi).

Ei koske admin-UI:ta.
