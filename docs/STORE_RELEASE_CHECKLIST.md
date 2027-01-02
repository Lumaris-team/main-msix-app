# Contrôle avant publication Microsoft Store

## Identité du paquet

- [ ] Récupérer le nom exact du package, le Publisher ID et les éventuelles valeurs d’identité depuis Partner Center.
- [ ] Remplacer dans `Package.appxmanifest` l’identité de développement (`Lumaris`, `CN=Lumaris`) par les valeurs Partner Center ; ne pas publier avec ces valeurs de démonstration.
- [ ] Incrémenter `Version` dans le projet et le manifeste et conserver l’architecture x64 annoncée.
- [ ] Vérifier nom affiché, éditeur, icônes, tuile, écran de lancement, langue et descriptions dans l’application et le paquet.

## Paquet et installation

- [ ] Compiler en Release sur Windows avec le SDK et les outils de packaging Microsoft requis.
- [ ] Produire le MSIX ou MSIX bundle signé pour Partner Center avec les dépendances nécessaires.
- [ ] Installer le paquet sur une machine Windows propre qui n’a pas les SDK de développement.
- [ ] Vérifier lancement, connexion, renouvellement de session, déconnexion, liens `lumaris://` et Jump List.
- [ ] Vérifier Internet, les permissions microphone, la reconnaissance vocale Windows et la synthèse locale avec une voix française Windows installée.
- [ ] Lancer Windows App Certification Kit sur le paquet exact et traiter les résultats avant l’envoi.

## Parcours fonctionnels

- [ ] Tâches, événements, dates, récurrences, plages incluses/exclues, recherches, filtres, corbeille et persistance après relancement.
- [ ] Profil, notifications du compte, pagination de l’historique de connexions et changement de mot de passe.
- [ ] Matières, chapitres, flashcards et édition/suppression.
- [ ] Planning et états de chargement/erreur ; notes, devoirs avec contenu et changements ÉcoleDirecte avec un compte de test autorisé.
- [ ] Confirmer que le client Windows ne transmet pas les identifiants ÉcoleDirecte et que les changements de devoir restent en attente jusqu’à un client compatible.
- [ ] Chat IA, modèle, préférences, historique, annulation, copie et affichage d’erreur lorsque le fournisseur est indisponible.
- [ ] Luma : verrouillage d’écoute, mute, silence, interruption, TTS, confirmation et refus d’une action.
- [ ] Fichiers : ouverture, création, renommage, suppression, annulation, import, limites de taille et erreurs de réseau.
- [ ] Outils, préférences, diagnostics serveur et réponse aux actions de mise à jour.
- [ ] Grapheur : fonction, suite explicite, suite récurrente, calculs numériques, valeurs manuelles, import/export et sauvegarde par matière.
- [ ] Création d’un LumaQuiz depuis une matière puis un chapitre ; contrôler les options de commentaires, le lien hôte privé et le lien invité.
- [ ] Rejoindre un LumaQuiz sans session, code invalide, annulation et ouverture de la bonne page web.

## Partner Center

- [ ] Fiche, description, mots-clés, captures et notes de version conformes à `MICROSOFT_STORE.md` et au paquet final.
- [ ] Déclarer le public, la classification d’âge, la publicité, le commerce, les fonctionnalités connectées et les traitements de données selon la version réellement livrée.
- [ ] Fournir un lien de confidentialité accessible sans compte et vérifier ses mentions avec l’exploitant responsable de cette publication.
- [ ] Renseigner les instructions de test et un compte de démonstration uniquement si Partner Center le demande ; ne jamais déposer de secret de production.
- [ ] Relire les commentaires de certification et préparer une réponse factuelle pour toute intégration externe ou fonction sensible.

## Après publication

- [ ] Vérifier l’installation depuis le Store, la version affichée et les journaux de démarrage.
- [ ] Surveiller les erreurs des workers sans demander à l’utilisateur de copier des jetons ou des données scolaires.
- [ ] Garder le lien de confidentialité et la fiche Store à jour quand les flux de données changent.
