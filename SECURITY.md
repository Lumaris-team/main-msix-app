# Signalement de sécurité

## Signaler une vulnérabilité

Ne publie pas de jeton, mot de passe, adresse e-mail, document scolaire ou détail exploitable dans une issue publique. Utilise le canal privé de sécurité du dépôt (GitHub Security Advisories lorsque celui-ci est disponible) et fournis le dépôt ou le composant touché, une version, un impact concret et les étapes de reproduction minimales.

N’envoyez pas de données réelles de compte Lumaris ou d’ÉcoleDirecte avec un signalement. Les captures doivent masquer les identifiants, notes, devoirs, URL privées et jetons.

## Principes de sécurité du client Windows

- Les requêtes d’API partent en HTTPS avec un jeton de session, sans envoyer les identifiants ÉcoleDirecte depuis ce client.
- La session locale est écrite dans `Windows.Security.Credentials.PasswordVault`. Le chemin JSON historique n’est utilisé que pour migration et est supprimé après migration réussie.
- Les téléchargements de fichiers sont ouverts seulement si le worker retourne une URL HTTPS.
- Les actions de modification proposées par Luma demandent une confirmation explicite.
- Les diagnostics et actions serveur passent par les routes authentifiées et les contrôles de rôle du worker principal.

Ces contrôles côté client ne remplacent pas les vérifications serveur. Ne pas ajouter de secret fournisseur, mot de passe, clé privée de signature ou jeton d’administration au dépôt.

## Avant publication

Vérifier la politique de confidentialité et les déclarations de données avec l’exploitant de la version Store. Tester un MSIX signé depuis Partner Center, les permissions microphone, les erreurs réseau et le renouvellement de session. Consulter aussi la [fiche Store et les contrôles de publication](docs/STORE_RELEASE_CHECKLIST.md).
