# Security policy

AppLauncher controls Docker on the owner's machine, so it is treated as a privileged tool.

- It never reads, logs or displays the contents of any application's `.env`; it only passes the file path to `docker compose`.
- It does not open network ports. The Docker Engine is reached through the local named pipe only.
- Secrets never belong in this repository (`.env` files are git-ignored, `detect-private-key` runs in pre-commit).
- The deploy workflow runs only after a merge to `main` on a self-hosted runner and never for pull requests.

To report a vulnerability, open a private security advisory on GitHub instead of a public issue.
