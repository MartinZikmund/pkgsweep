# Releasing

For maintainers. A version can't be replaced once it's on NuGet, so everything before step 4 can be undone, and nothing after it.

## Once

1. **nuget.org:** [add a trusted publishing policy](https://www.nuget.org/account/trustedpublishing) with owner `MartinZikmund`, repository `pkgsweep`, workflow file `release.yml` and environment `release`. Allow new packages and new versions of `pkgsweep` and `pkgsweep.*`; the second one covers the package of each platform.
2. **GitHub:** create the environment `release` in the repository settings. Add yourself as a required reviewer, and add the secret `NUGET_USER` with the nuget.org user name of whoever created the policy (not the email). It can differ from the GitHub name.

## Each release

1. Check that CI is green on `main`, and that the README and `docs` describe what you're about to release.
2. Tag it: `git tag v1.0.0 && git push origin v1.0.0`
3. The [release workflow](https://github.com/MartinZikmund/pkgsweep/actions/workflows/release.yml) builds and tries all packages and the app, and creates a **draft** release with the downloads. Its artifacts include screenshots of the app on each platform. Check the draft.
4. Approve the job "Publish to NuGet".
5. Publish the draft.
