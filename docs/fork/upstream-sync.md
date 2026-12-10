# Pulling mRemoteNG updates into the fork

The fork's `v1.78.2-dev` branch tracks `mRemoteNG/mRemoteNG`. The `fork/web-rendering` branch contains the fork's browser changes. Merge updates into the working branch so its commits and review history stay intact.

Start with a clean checkout and confirm that `origin` is the fork and `upstream` is the original repository.

```powershell
git status --short --branch
git remote -v
git fetch upstream
git switch v1.78.2-dev
git merge --ff-only upstream/v1.78.2-dev
git push origin v1.78.2-dev
git switch fork/web-rendering
git merge v1.78.2-dev
```

If the fast-forward check fails, inspect the commits on the fork's tracking branch before moving it. If the merge into the work branch conflicts, review each conflict against the updated upstream implementation and the browser tests.

Build on Windows with the toolchain in the repository's README. Run the tests for web addresses, certificate pins, opening connections and saving connection files. Verify HTTP and HTTPS in tabs, a matching and mismatched self-signed certificate, session isolation, and opening a saved connection in the Windows default browser before publishing a build.

GitHub's **Sync fork** action can also update the tracking branch. Fetch the result and merge it into the fork's work branch before building. The installed application's update channel is a separate release setting. Check it when preparing the fork's first installer.
