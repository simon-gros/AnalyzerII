//! JSON request/result for `analyzer_profile_resolve` (docs/ABI.md, "Profile resolution").
//! Safe code only; the exported function in lib.rs handles pointers and buffers.
use analyzer_core::profile::{self, Document, Error, Layout, Target};
use serde::Deserialize;
use serde_json::{Value, json};

/// Largest accepted request: up to 8 layers of at most 1 MiB each plus JSON escaping.
pub const MAX_REQUEST: usize = 16 << 20;

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Request {
    catalog: Vec<Doc>,
    id: String,
    #[serde(default)]
    local: Option<Doc>,
    #[serde(default)]
    target: Option<Target>,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Doc {
    name: String,
    text: String,
}

fn error_json(e: &Error) -> Value {
    json!({ "path": e.path, "message": e.message, "source": e.source })
}

fn layout_json(l: &Layout) -> Value {
    json!({
        "target": l.target,
        "exact": l.exact,
        "scaleNum": l.scale_num,
        "scaleDen": l.scale_den,
        "anchors": l.anchors.iter().map(|a| json!({
            "id": a.id, "x": a.x, "y": a.y, "rgb": a.rgb, "tolerance": a.tolerance,
        })).collect::<Vec<_>>(),
        "regions": l.regions.iter().map(|r| json!({
            "id": r.id,
            "x": r.rect.x, "y": r.rect.y, "width": r.rect.width, "height": r.rect.height,
            "anchors": r.anchors.iter().map(|&i| l.anchors[i].id.as_str()).collect::<Vec<_>>(),
        })).collect::<Vec<_>>(),
    })
}

/// Resolves a request. `Err(())` means the request itself is malformed (caller bug);
/// profile and layout problems are reported inside the returned JSON.
pub fn resolve_json(request: &[u8]) -> Result<String, ()> {
    if request.len() > MAX_REQUEST {
        return Err(());
    }
    let req: Request = serde_json::from_slice(request).map_err(|_| ())?;
    let catalog: Vec<Document> = req
        .catalog
        .iter()
        .map(|d| Document {
            name: &d.name,
            bytes: d.text.as_bytes(),
        })
        .collect();
    let local = req.local.as_ref().map(|d| Document {
        name: &d.name,
        bytes: d.text.as_bytes(),
    });
    let result = match profile::resolve(&catalog, &req.id, local.as_ref()) {
        Err(e) => json!({ "ok": false, "error": error_json(&e) }),
        Ok(r) => {
            let (layout, layout_error) = match req.target.map(|t| r.profile.layout(t)) {
                None => (Value::Null, Value::Null),
                Some(Ok(l)) => (layout_json(&l), Value::Null),
                Some(Err(e)) => (Value::Null, error_json(&e)),
            };
            json!({
                "ok": true,
                "chain": r.chain,
                "baseDigest": r.base_digest,
                "profile": r.profile,
                "layout": layout,
                "layoutError": layout_error,
            })
        }
    };
    Ok(result.to_string())
}

#[cfg(test)]
mod tests {
    use super::*;
    const DEMO: &str = include_str!("../../../profiles/demo/base.json");
    const SCALED: &str = include_str!("../../../profiles/demo/scaled.json");

    fn request(id: &str, extra: Value) -> Vec<u8> {
        let mut v = json!({
            "catalog": [{"name": "demo/base.json", "text": DEMO}, {"name": "demo/scaled.json", "text": SCALED}],
            "id": id,
        });
        v.as_object_mut()
            .unwrap()
            .extend(extra.as_object().unwrap().clone());
        v.to_string().into_bytes()
    }
    fn run(id: &str, extra: Value) -> Value {
        serde_json::from_str(&resolve_json(&request(id, extra)).unwrap()).unwrap()
    }

    #[test]
    fn resolves_and_lays_out_for_a_target() {
        let v = run(
            "demo-scaled",
            json!({"target": {"width": 2560, "height": 1440, "uiScalePercent": 100}}),
        );
        assert_eq!(v["ok"], true);
        assert_eq!(v["chain"], json!(["demo/base.json", "demo/scaled.json"]));
        assert_eq!(v["profile"]["scaling"], "uiScaleHeight");
        assert_eq!(v["profile"]["regions"][0]["attach"], "topLeft");
        let r = &v["layout"]["regions"][0];
        assert_eq!(
            [&r["x"], &r["y"], &r["width"], &r["height"]],
            [&json!(112), &json!(85), &json!(427), &json!(128)]
        );
        assert_eq!(r["anchors"], json!(["panel.corner"]));
        assert_eq!(
            (
                v["layout"]["scaleNum"].clone(),
                v["layout"]["scaleDen"].clone()
            ),
            (json!(4), json!(3))
        );
        assert!(v["layoutError"].is_null());
        assert!(v["baseDigest"].as_str().unwrap().starts_with("fnv1a64:"));
    }

    #[test]
    fn profile_and_layout_errors_are_data() {
        let v = run(
            "demo",
            json!({"target": {"width": 2560, "height": 1440, "uiScalePercent": 100}}),
        );
        assert_eq!(v["ok"], true);
        assert!(v["layout"].is_null());
        assert_eq!(v["layoutError"]["path"], "scaling");

        let local = json!({"schemaVersion": 2, "overrides": {"id": "demo", "digest": "fnv1a64:0000000000000000"}});
        let v = run(
            "demo",
            json!({"local": {"name": "local/demo.json", "text": local.to_string()}}),
        );
        assert_eq!(v["ok"], false);
        assert_eq!(
            v["error"],
            json!({"path": "overrides.digest", "message": "baseline changed since this override was saved; review and save it again", "source": "local/demo.json"})
        );
        assert_eq!(run("missing", json!({}))["error"]["path"], "id");
    }

    #[test]
    fn malformed_requests_are_rejected() {
        for bad in [
            &b"not json"[..],
            br#"{"catalog": [], "id": "demo", "extra": 1}"#,
            br#"{"catalog": [{"name": "a"}], "id": "demo"}"#,
            br#"{"id": "demo"}"#,
            br#"{"catalog": [], "id": "demo", "target": {"width": 1}}"#,
        ] {
            assert!(
                resolve_json(bad).is_err(),
                "{}",
                String::from_utf8_lossy(bad)
            );
        }
        assert!(resolve_json(&vec![b' '; MAX_REQUEST + 1]).is_err());
    }
}
