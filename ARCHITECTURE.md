# Architecture Windows

## Couches

### Application et navigation

- `App.xaml.cs` crée une fenêtre unique, traite l’activation du protocole `lumaris://` et installe les raccourcis Jump List.
- `MainWindow.xaml` décrit la navigation WinUI. `MainWindow.xaml.cs` gère les routes et l’état de connexion.
- Les pages sont dans `Views/`. Elles appellent le client API ou le store ; elles ne construisent pas directement les URL des workers.

### Services

- `AuthManager` réalise la connexion et le renouvellement de session. Le JWT et le jeton à usage unique sont conservés dans le coffre d’identifiants Windows.
- `ApiClient` joint le `main-client-worker` de l’instance du compte, ajoute le JWT, renouvelle une session après 401, puis déplie l’enveloppe JSON `{ resp }`.
- `Store` charge les tables du workspace nécessaires aux tâches, matières et chapitres. Un chargement concurrent n’écrase pas la promesse déjà en cours.
- `ThemeService` applique les couleurs et la typographie. `UiKit` fournit les cartes et contrôles communs.
- `CalcEval` évalue les expressions de la calculatrice ; `FunctionEvaluator` interprète les fonctions et suites du grapheur sans exécuter de code arbitraire.

### Routes et données

L’application contacte directement le worker principal d’instance. Celui-ci valide la session puis route la demande par bindings vers les workers concernés. Les secrets des services ne sont pas obtenus par l’app Windows.

Les vues ÉcoleDirecte lisent le miroir fourni par le worker principal. Le client Windows n’a aucun flux de connexion directe à ÉcoleDirecte ; ses choix de statut de devoir sont envoyés à la file de synchronisation.

`SchoolPage` présente les notes, les devoirs et leur contenu, puis les cours annulés ou modifiés. Les options de présentation des notes et de regroupement des devoirs utilisent `app.settings.display` dans les préférences workspace.

`AiPage`, `LumaPage`, `ToolsPage` et `GraphPage` appellent leurs routes via `ApiClient`. Le grapheur prend en charge les fonctions, les suites explicites et récurrentes et les points saisis. Les calculs de dérivée, d’intégrale et de primitive sont numériques ; les documents de graphique sont enregistrés par matière via `subjects/graphs/*` ou échangés en fichier JSON.

Luma utilise les routes `/api/luma/*`. Ses actions de modification sont présentées comme proposition puis confirmation. La reconnaissance Windows utilise la fin de phrase du moteur natif et met le micro en pause après 20 secondes sans parole. La création LumaQuiz passe par `/api/quiz/create` avec la session de l’auteur ; les participants invités utilisent le site public et le code du quiz. L’écran hôte ouvre le worker du compte créateur avec sa clé propre au quiz.

`AccountPage` utilise les routes de profil, notifications, historique de connexions et mot de passe déjà exposées par le worker. `SettingsPage` gère les préférences d’affichage, le modèle Gemini du traducteur et les diagnostics/actions serveur authentifiés.

## Flux d’une requête authentifiée

```text
Vue WinUI → ApiClient → HTTPS + JWT → main-client-worker
                                      ├─ contrôle session / rôle
                                      ├─ route vers worker lié
                                      └─ { resp: résultat } → ApiClient → vue
```

L’API est pilotée par les workers côté serveur. Les écrans doivent afficher l’indisponibilité ou l’erreur renvoyée sans transformer un échec en données vides présentées comme valides.

## Package

Le projet cible `net8.0-windows10.0.19041.0`, x64, WinUI 3 et un paquet MSIX. `Package.appxmanifest` contient l’extension de protocole `lumaris` ainsi que les capacités Internet et microphone. L’identité actuelle du manifeste est locale et doit être remplacée par l’identité Partner Center avant une soumission.

## Répertoires résiduels

Les dossiers `src/`, `package.json`, `package-lock.json` et `wrangler.jsonc` viennent d’un ancien échafaudage Worker et ne sont pas utilisés par le projet WinUI `.csproj`. Ils sont conservés jusqu’à une suppression séparée après vérification de leur historique ; ils ne font pas partie du paquet Windows.
