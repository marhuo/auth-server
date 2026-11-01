TypeGen generate
Add-Migration InitialCreate -OutputDir Persistence/Migrations -Project AuthServer.Infrastructure -StartupProject AuthServer.Web

CSS (Tailwind + daisyUI): wwwroot/css/site.css -> wwwroot/css/site.min.css
npm install
npm run build
npm run watch
