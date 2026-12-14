//! Offline cache manifest. Never mutate the supplied model directory or fetch missing files.
use crate::OpenError;
use sha2::{Digest, Sha256};
use std::{fs::File, io, path::Path};

pub const VERSION: &str = "pp-ocrv6-medium/oar-0.11.2/v1";
// oar-ocr-core 0.11.2 registry. Pin both models and the matching vocabulary.
pub const FILES: [(&str, u64, &str); 3] = [
    (
        "pp-ocrv6_medium_det.onnx",
        62032837,
        "eb13b44b25bb36f89528b68720af8a61d9cf381176107f465db1757b65d086e1",
    ),
    (
        "pp-ocrv6_medium_rec.onnx",
        76554979,
        "9c09abf0957f7968c7586464b7397b84ad2387a0497a351af40e9acc71b673ba",
    ),
    (
        "ppocrv6_dict.txt",
        74947,
        "b5f2bfe2bdd9448429e3e82b51c789775d9b42f2403d082b00662eb77e401c5d",
    ),
];

fn check(path: &Path, name: &'static str, size: u64, expected: &str) -> Result<(), OpenError> {
    let mut file = File::open(path).map_err(|_| OpenError::Missing(name))?;
    let meta = file.metadata().map_err(|_| OpenError::Missing(name))?;
    if !meta.is_file() || meta.len() != size {
        return Err(OpenError::Integrity(name));
    }
    let mut hash = Sha256::new();
    io::copy(&mut file, &mut hash).map_err(|_| OpenError::Missing(name))?;
    if format!("{:x}", hash.finalize()) != expected {
        return Err(OpenError::Integrity(name));
    }
    Ok(())
}

/// Report every missing or damaged file in one pass, without initializing ONNX Runtime.
pub fn inspect(root: &Path) -> [Result<(), OpenError>; FILES.len()] {
    FILES.map(|(name, size, hash)| check(&root.join(name), name, size, hash))
}

pub fn verify(root: &Path) -> Result<(), OpenError> {
    for (name, size, hash) in FILES {
        check(&root.join(name), name, size, hash)?;
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn same_length_corruption_is_not_ready() {
        let file = std::env::temp_dir().join(format!("ocr-digest-{}", std::process::id()));
        let expected = format!("{:x}", Sha256::digest(b"abc"));
        std::fs::write(&file, b"abc").unwrap();
        assert_eq!(check(&file, "test", 3, &expected), Ok(()));
        std::fs::write(&file, b"abd").unwrap();
        assert_eq!(
            check(&file, "test", 3, &expected),
            Err(OpenError::Integrity("test"))
        );
        std::fs::remove_file(file).unwrap();
    }
}
