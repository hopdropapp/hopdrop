# Releasing

Each platform has its own version, changelog and tags (`macos-v*`,
`windows-v*`). How to release one: [apple/README.md](apple/README.md#release)
and [windows/README.md](windows/README.md#release). These rules hold for all of
them.

- **Release straight away.** Write the changelog section and run the release
  script. Don't start with a "Run workflow" build to see whether it passes; the
  release is the check.
- **A failed release is fixed and released again under the same version.**
  Commit the fix to main and run the script again with that version. It moves
  the tag to the fix and pushes it; on macOS it also deletes the release a
  failed run left behind, if the version didn't reach the update feed. The
  changelog section stays as written.
- **Versions don't skip.** The next release is the one after the last published
  version: 0.1.1 after 0.1.0, never 0.1.3. A failed version is released again,
  not left behind for the next number.
- **What went out stays out.** A version that was published (on macOS: released
  and in the update feed) is never released again; the scripts refuse. Its
  fixes ship as the next version.
