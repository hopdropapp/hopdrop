//! Turning paths into offer entries, and offer entries back into safe paths.

use std::{
    collections::HashMap,
    path::{Component, Path, PathBuf},
};

use crate::protocol::WireFile;

/// A file to send: where it is, and the relative path the receiver will see.
#[derive(Debug, Clone)]
pub struct Source {
    pub abs: PathBuf,
    pub wire: WireFile,
}

/// Lists every file under the given paths. Folders keep their name as the
/// first path component. Symlinks and `.DS_Store` files are skipped.
pub fn collect(paths: &[PathBuf]) -> std::io::Result<Vec<Source>> {
    let mut out = Vec::new();
    for p in paths {
        let meta = std::fs::symlink_metadata(p)?;
        let name = p
            .file_name()
            .and_then(|n| n.to_str())
            .ok_or_else(|| std::io::Error::other(format!("unusable name: {}", p.display())))?
            .to_string();
        if meta.is_dir() {
            walk(p, &name, &mut out)?;
        } else if meta.is_file() {
            out.push(Source { abs: p.clone(), wire: WireFile { path: name, size: meta.len() } });
        }
    }
    Ok(out)
}

fn walk(dir: &Path, rel: &str, out: &mut Vec<Source>) -> std::io::Result<()> {
    let mut entries: Vec<_> = std::fs::read_dir(dir)?.collect::<Result<_, _>>()?;
    entries.sort_by_key(|e| e.file_name());
    for entry in entries {
        let Some(name) = entry.file_name().to_str().map(str::to_string) else { continue };
        if name == ".DS_Store" {
            continue;
        }
        let ty = entry.file_type()?;
        let child = format!("{rel}/{name}");
        if ty.is_dir() {
            walk(&entry.path(), &child, out)?;
        } else if ty.is_file() {
            let size = entry.metadata()?.len();
            out.push(Source { abs: entry.path(), wire: WireFile { path: child, size } });
        }
    }
    Ok(())
}

/// Checks a relative path from the network: plain names only, no `..`,
/// no absolute paths, no empty parts.
pub fn sanitize(rel: &str) -> Option<PathBuf> {
    if rel.is_empty() || rel.contains('\\') || rel.contains('\0') {
        return None;
    }
    let mut out = PathBuf::new();
    for part in rel.split('/') {
        let mut c = Path::new(part).components();
        match (c.next(), c.next()) {
            (Some(Component::Normal(n)), None) => out.push(n),
            _ => return None,
        }
    }
    Some(out)
}

/// Picks where incoming files go. A top-level name that already exists in
/// the folder gets " (2)", " (3)", … so nothing is overwritten. Files inside
/// the same incoming folder stay together.
pub struct Placement {
    root: PathBuf,
    renamed: HashMap<String, String>,
}

impl Placement {
    pub fn new(root: PathBuf) -> Self {
        Self { root, renamed: HashMap::new() }
    }

    pub fn target(&mut self, rel: &Path) -> PathBuf {
        let mut parts = rel.components().map(|c| c.as_os_str().to_string_lossy().into_owned());
        let first = parts.next().unwrap_or_default();
        let top = match self.renamed.get(&first) {
            Some(t) => t.clone(),
            None => {
                let t = free_name(&self.root, &first, &self.renamed);
                self.renamed.insert(first, t.clone());
                t
            }
        };
        let mut out = self.root.join(top);
        for p in parts {
            out.push(p);
        }
        out
    }

    /// Top-level names written so far, as full paths.
    pub fn tops(&self) -> Vec<String> {
        let mut v: Vec<_> = self.renamed.values().map(|t| self.root.join(t).to_string_lossy().into_owned()).collect();
        v.sort();
        v
    }
}

fn free_name(root: &Path, name: &str, taken: &HashMap<String, String>) -> String {
    let in_use = |n: &str| root.join(n).exists() || taken.values().any(|t| t == n);
    if !in_use(name) {
        return name.to_string();
    }
    let (stem, ext) = match name.rfind('.') {
        Some(i) if i > 0 => (&name[..i], &name[i..]),
        _ => (name, ""),
    };
    (2..).map(|n| format!("{stem} ({n}){ext}")).find(|n| !in_use(n)).expect("an unused name exists")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn sanitize_refuses_escapes() {
        assert_eq!(sanitize("a/b.txt"), Some(PathBuf::from("a/b.txt")));
        assert_eq!(sanitize("..."), Some(PathBuf::from("...")));
        for bad in ["", "/etc/passwd", "../x", "a/../b", "a//b", "a/./b", "C:\\x", ".", ".."] {
            assert_eq!(sanitize(bad), None, "{bad}");
        }
    }

    #[test]
    fn collect_walks_folders_and_names_them() {
        let dir = tempfile::tempdir().unwrap();
        let root = dir.path().join("Shoot");
        std::fs::create_dir_all(root.join("raw")).unwrap();
        std::fs::write(root.join("a.jpg"), b"aa").unwrap();
        std::fs::write(root.join("raw/b.cr3"), b"bbb").unwrap();
        std::fs::write(root.join(".DS_Store"), b"x").unwrap();
        let note = dir.path().join("note.txt");
        std::fs::write(&note, b"n").unwrap();
        let got = collect(&[root, note]).unwrap();
        let wire: Vec<_> = got.iter().map(|s| (s.wire.path.as_str(), s.wire.size)).collect();
        assert_eq!(wire, vec![("Shoot/a.jpg", 2), ("Shoot/raw/b.cr3", 3), ("note.txt", 1)]);
    }

    #[test]
    fn placement_never_overwrites() {
        let dir = tempfile::tempdir().unwrap();
        std::fs::write(dir.path().join("photo.jpg"), b"old").unwrap();
        std::fs::create_dir(dir.path().join("Shoot")).unwrap();
        let mut p = Placement::new(dir.path().to_path_buf());
        assert_eq!(p.target(Path::new("photo.jpg")), dir.path().join("photo (2).jpg"));
        assert_eq!(p.target(Path::new("Shoot/a.jpg")), dir.path().join("Shoot (2)/a.jpg"));
        assert_eq!(p.target(Path::new("Shoot/raw/b.jpg")), dir.path().join("Shoot (2)/raw/b.jpg"));
        assert_eq!(p.target(Path::new("new.txt")), dir.path().join("new.txt"));
    }
}
