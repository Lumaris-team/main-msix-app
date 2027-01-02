# Lumaris pour Windows

Client Windows de Lumaris, construit avec WinUI 3 et .NET 8. L’application se connecte au workspace Lumaris du compte saisi et utilise les mêmes données et workers que le site et les autres clients.

## Fonctionnalités

- **Workspace** : accueil, tâches et événements, matières, chapitres, flashcards et planning.
- **Compte** : profil d’affichage, notifications Lumaris, historique des connexions et changement de mot de passe.
- **Récurrence** : création de tâches ou d’événements récurrents, avec périodes incluses et exclues définies par dates de début et de fin.
- **ÉcoleDirecte** : consultation des notes, devoirs avec contenu et cours annulés ou modifiés conservés dans le miroir Lumaris. L’app Windows n’envoie pas d’identifiants à ÉcoleDirecte. Les changements d’état d’un devoir attendent la prochaine synchronisation d’un appareil qui peut dialoguer avec ÉcoleDirecte.
- **IA** : conversations avec sélection de modèle et de catégorie, préférences de réponse, copie d’une réponse ou d’un bloc de code, historique et reprise des conversations.
- **Luma** : conversation vocale et écrite, reconnaissance et synthèse vocale Windows en français. La synthèse utilise une voix française installée et lit le texte localement sur l’appareil. L’espace parent est en lecture seule et ne conserve pas les conversations.
- **Fichiers** : navigation, création de dossiers, renommage, suppression, ouverture et envoi de fichiers jusqu’à 64 Mio par fichier.
- **Outils** : calculatrice avec historique synchronisé, convertisseur, traducteur Gemini configurable et grapheur de fonctions, suites explicites ou récurrentes et valeurs manuelles. Le grapheur calcule des dérivées, tangentes, primitives numériques, intégrales et zéros par méthodes numériques. Les graphiques peuvent rester en brouillon, être exportés ou être enregistrés dans la matière choisie.
- **Réglages** : apparence, typographie, préférences d’affichage, état des services, diagnostics et actions de mise à jour proposées par le compte.
- **Accès rapide** : liens `lumaris://` et raccourcis dans la Jump List Windows.
- **LumaQuiz** : création depuis une matière ou un chapitre, réglage des questions et des commentaires de Luma, puis ouverture de l’écran de contrôle ou participation. Les invités peuvent saisir le code et ouvrir la partie dans le navigateur sans créer de compte Lumaris.

Les fonctions d’administration serveur sont soumises aux droits renvoyés par le worker principal. Les diagnostics partiels affichent leur indisponibilité au lieu de présenter un résultat comme complet.

## Architecture

```text
WinUI 3 views
  ├─ AuthManager — session et renouvellement JWT
  ├─ ApiClient — API JSON authentifiée du main-client-worker
  ├─ Store — tâches, matières, chapitres et métadonnées du workspace
  └─ ThemeService / UiKit — thème, cartes et composants communs

main-client-worker
  ├─ authentication-client-worker (connexion / échange de session)
  ├─ AI, Luma, fichiers, ÉcoleDirecte, tâches et autres workers par bindings
  └─ D1 et stockage configurés pour le compte Lumaris
```

`Views/` contient les écrans. `Services/ApiClient.cs` centralise les appels réseau, `Services/AuthManager.cs` gère la session Windows, `Services/Store.cs` garde les données workspace chargées pour les vues, `Services/CalcEval.cs` évalue les expressions de la calculatrice et `Services/FunctionEvaluator.cs` interprète les fonctions du grapheur sans exécuter de code arbitraire.

## Prérequis de développement

- Windows 10 version 19041 ou ultérieure, ou Windows 11.
- Visual Studio 2022 avec la charge de travail **Développement de l’interface utilisateur d’application multiplateforme .NET** et le SDK Windows indiqué dans `Lumaris.csproj`.
- .NET 8 SDK.
- Un compte Lumaris configuré avec les workers nécessaires. Le dépôt ne contient pas de serveur de développement autonome.

Ouvrir `Lumaris.csproj` dans Visual Studio, restaurer NuGet puis lancer la cible `x64`. Pour produire le paquet local :

```powershell
dotnet restore Lumaris.csproj
dotnet build Lumaris.csproj -c Release -p:Platform=x64
dotnet publish Lumaris.csproj -c Release -p:Platform=x64
```

La génération d’un MSIX prêt pour le Store doit être faite avec l’identité de package et le certificat issus de Partner Center. Les valeurs d’identité locales du manifeste sont des valeurs de développement tant qu’elles n’ont pas été remplacées par celles du compte Store.

## Session, données et permissions

La session Windows est conservée dans le coffre d’identifiants Windows. Les anciens fichiers de session en clair sont migrés vers ce coffre lorsqu’ils sont encore lisibles, puis supprimés. Les requêtes API utilisent HTTPS et le JWT de la session.

L’application demande l’accès à Internet pour joindre Lumaris et l’accès au microphone pour la reconnaissance vocale de Luma. La reconnaissance vocale utilise les composants Windows disponibles sur l’appareil ; la transcription obtenue est envoyée au service Lumaris lorsque l’utilisateur demande une réponse de Luma. L’app ne reçoit ni ne stocke les identifiants de connexion ÉcoleDirecte.

Les données de workspace, les préférences et l’historique IA peuvent être traités et conservés par les services Lumaris associés au compte. Pour les informations publiées sur les flux et les droits, consulter <https://lumaris.fr.eu.org/security#rgpd>.

## Documentation Store

- [Fiche Microsoft Store et textes proposés](docs/MICROSOFT_STORE.md)
- [Préparation du paquet et contrôle avant soumission](docs/STORE_RELEASE_CHECKLIST.md)

Ces documents ne remplacent pas les déclarations de confidentialité et de contenu à remplir dans Partner Center pour le paquet effectivement soumis.

## Limites de validation connues

La compilation, le Windows App Certification Kit, l’installation propre et la validation de la fiche Partner Center doivent être exécutés sur une machine Windows avec les outils Microsoft et l’identité Store du compte. Aucun résultat de certification ou de publication n’est supposé par ce dépôt.
