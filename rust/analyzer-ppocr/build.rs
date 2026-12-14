fn main() {
    // ORT supplied via ORT_LIB_LOCATION needs the Windows SDK import library.
    if cfg!(feature = "medium") {
        println!("cargo:rustc-link-lib=DirectML");
    }
}
