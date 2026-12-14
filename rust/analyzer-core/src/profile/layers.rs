//! Profile inheritance and local overrides, merged in memory into one validated [`Profile`].
//!
//! Inputs are borrowed bytes; nothing is written back. A tracked layer names its parent with
//! `extends`; a local override names the profile it applies to and the digest of the merged
//! baseline it was saved against, so a changed baseline is reported instead of silently patched.
use super::{Error, MAX_BYTES, Profile, VERSION, check, error, identifier};
use serde::de::{self, Deserialize, Deserializer, MapAccess, SeqAccess, Visitor};
use serde_json::{Map, Value};
use std::collections::{BTreeMap, HashSet};
use std::fmt;

/// Longest `extends` chain, counting the requested profile.
pub const MAX_DEPTH: usize = 8;
/// Collections merged by entry `id`; every other array is replaced whole.
const KEYED: [&str; 3] = ["anchors", "regions", "detectors"];

/// One JSON document and the name shown in diagnostics (for example a relative file path).
#[derive(Debug, Clone, Copy)]
pub struct Document<'a> {
    pub name: &'a str,
    pub bytes: &'a [u8],
}

#[derive(Debug)]
pub struct Resolved {
    pub profile: Profile,
    /// Layer names from root to the requested profile, then the local override if applied.
    pub chain: Vec<String>,
    /// Digest of the merged tracked layers; store it in a local override's `overrides.digest`.
    pub base_digest: String,
}

/// Merges the `extends` chain of `id` found in `catalog`, then applies `local` if given.
/// Unrelated catalog documents that fail to parse are ignored unless `id` cannot be found.
/// Errors carry the merged-profile path and, where known, the document that set it.
pub fn resolve(
    catalog: &[Document],
    id: &str,
    local: Option<&Document>,
) -> Result<Resolved, Error> {
    identifier(id, "id")?;
    let mut parsed = Vec::new();
    let mut first_failure = None;
    for doc in catalog {
        match layer_root(doc) {
            Ok(root) => parsed.push((doc.name, root)),
            Err(e) => {
                first_failure.get_or_insert(e);
            }
        }
    }
    let lookup = |want: &str, from: &str| find(&parsed, first_failure.as_ref(), want, from);

    // Walk from the requested profile to its root.
    let mut chain = Vec::new();
    let mut seen = HashSet::new();
    let (mut name, mut root) = lookup(id, "")?;
    loop {
        let current = root.get("id").and_then(Value::as_str).unwrap_or_default();
        check(
            seen.insert(current.to_owned()),
            "extends",
            "inheritance cycle",
        )
        .map_err(|e| with_source(e, name))?;
        chain.push((name, root));
        check(
            chain.len() <= MAX_DEPTH,
            "extends",
            "inheritance deeper than 8 layers",
        )
        .map_err(|e| with_source(e, name))?;
        match root.get("extends") {
            None => break,
            Some(Value::String(parent)) => {
                identifier(parent, "extends").map_err(|e| with_source(e, name))?;
                (name, root) = lookup(parent, name)?;
            }
            Some(_) => return Err(sourced("extends", "expected profile id", name)),
        }
    }
    chain.reverse();

    let mut merged = Map::new();
    let mut prov = Prov::Obj(0, BTreeMap::new());
    let mut names = Vec::new();
    for (layer, (name, root)) in chain.iter().enumerate() {
        let mut patch = (*root).clone();
        patch.remove("extends");
        merge_object(&mut merged, &mut prov, patch, layer, "", true)
            .map_err(|e| with_source(e, name))?;
        names.push((*name).to_owned());
    }
    let base_digest = digest(&Value::Object(merged.clone()));

    if let Some(doc) = local {
        let mut patch = layer_root(doc)?;
        let fail = |path: &str, msg: &str| sourced(path, msg, doc.name);
        for key in ["id", "extends"] {
            if patch.contains_key(key) {
                return Err(fail(key, "not allowed in a local override"));
            }
        }
        let Some(Value::Object(target)) = patch.remove("overrides") else {
            return Err(fail("overrides", "expected object with id and digest"));
        };
        if let Some(key) = target.keys().find(|k| *k != "id" && *k != "digest") {
            return Err(fail(&format!("overrides.{key}"), "unknown field"));
        }
        if target.get("id").and_then(Value::as_str) != Some(id) {
            return Err(fail("overrides.id", &format!("expected `{id}`")));
        }
        if target.get("digest").and_then(Value::as_str) != Some(base_digest.as_str()) {
            return Err(fail(
                "overrides.digest",
                "baseline changed since this override was saved; review and save it again",
            ));
        }
        merge_object(&mut merged, &mut prov, patch, names.len(), "", true)
            .map_err(|e| with_source(e, doc.name))?;
        names.push(doc.name.to_owned());
    }

    let bytes =
        serde_json::to_vec(&Value::Object(merged)).map_err(|e| error("$", &e.to_string()))?;
    let profile = Profile::parse(&bytes).map_err(|mut e| {
        e.source = prov.layer_at(&e.path).map(|layer| names[layer].clone());
        e
    })?;
    Ok(Resolved {
        profile,
        chain: names,
        base_digest,
    })
}

type Root = Map<String, Value>;

fn find<'p>(
    parsed: &'p [(&'p str, Root)],
    first_failure: Option<&Error>,
    want: &str,
    from: &str,
) -> Result<(&'p str, &'p Root), Error> {
    let mut hits = parsed
        .iter()
        .filter(|(_, root)| root.get("id").and_then(Value::as_str) == Some(want));
    let Some((name, root)) = hits.next() else {
        return Err(match (first_failure, from.is_empty()) {
            (Some(e), true) => e.clone(),
            (None, true) => error("id", &format!("unknown profile `{want}`")),
            _ => sourced("extends", &format!("unknown profile `{want}`"), from),
        });
    };
    if let Some((other, _)) = hits.next() {
        return Err(sourced(
            "id",
            &format!("profile `{want}` is defined more than once (also in {name})"),
            other,
        ));
    }
    Ok((name, root))
}

fn sourced(path: &str, message: &str, source: &str) -> Error {
    with_source(error(path, message), source)
}
fn with_source(mut e: Error, source: &str) -> Error {
    e.source = Some(source.to_owned());
    e
}

/// Parses one layer: an object of at most 1 MiB, duplicate keys rejected, schema version 2.
fn layer_root(doc: &Document) -> Result<Map<String, Value>, Error> {
    let fail = |path: &str, msg: &str| sourced(path, msg, doc.name);
    check(doc.bytes.len() <= MAX_BYTES, "$", "profile exceeds 1 MiB")
        .map_err(|e| with_source(e, doc.name))?;
    let mut de = serde_json::Deserializer::from_slice(doc.bytes);
    let Strict(value) = Strict::deserialize(&mut de).map_err(|e| fail("$", &e.to_string()))?;
    de.end().map_err(|e| fail("$", &e.to_string()))?;
    let Value::Object(root) = value else {
        return Err(fail("$", "expected object"));
    };
    if root.get("schemaVersion") != Some(&Value::from(VERSION)) {
        return Err(fail("schemaVersion", "expected profile version 2"));
    }
    Ok(root)
}

/// Which layer last set each part of the merged document.
#[derive(Debug)]
enum Prov {
    Leaf(usize),
    Obj(usize, BTreeMap<String, Prov>),
    Arr(usize, Vec<Prov>),
}
impl Prov {
    fn of(value: &Value, layer: usize) -> Self {
        match value {
            Value::Object(m) => Prov::Obj(
                layer,
                m.iter()
                    .map(|(k, v)| (k.clone(), Prov::of(v, layer)))
                    .collect(),
            ),
            Value::Array(a) => Prov::Arr(layer, a.iter().map(|v| Prov::of(v, layer)).collect()),
            _ => Prov::Leaf(layer),
        }
    }
    fn layer(&self) -> usize {
        match self {
            Prov::Leaf(l) | Prov::Obj(l, _) | Prov::Arr(l, _) => *l,
        }
    }
    /// Deepest known node along an error path such as `regions[2].anchors[0]`.
    fn layer_at(&self, path: &str) -> Option<usize> {
        if path.is_empty() || path == "$" {
            return None;
        }
        let mut node = self;
        let mut found = None;
        for segment in path.split('.') {
            let (key, indices) = match segment.find('[') {
                Some(i) => (&segment[..i], &segment[i..]),
                None => (segment, ""),
            };
            if !key.is_empty() {
                let Prov::Obj(_, children) = node else { break };
                let Some(child) = children.get(key) else {
                    break;
                };
                node = child;
                found = Some(node.layer());
            }
            for index in indices.split(['[', ']']).filter(|s| !s.is_empty()) {
                let (Prov::Arr(_, items), Ok(i)) = (node, index.parse::<usize>()) else {
                    return found;
                };
                let Some(item) = items.get(i) else {
                    return found;
                };
                node = item;
                found = Some(node.layer());
            }
        }
        found
    }
}

fn join(path: &str, key: &str) -> String {
    if path.is_empty() {
        key.to_owned()
    } else {
        format!("{path}.{key}")
    }
}

fn merge_object(
    dst: &mut Map<String, Value>,
    prov: &mut Prov,
    src: Map<String, Value>,
    layer: usize,
    path: &str,
    top: bool,
) -> Result<(), Error> {
    let Prov::Obj(owner, children) = prov else {
        unreachable!("object provenance")
    };
    *owner = layer;
    for (key, value) in src {
        let here = join(path, &key);
        if top && KEYED.contains(&key.as_str()) {
            let Value::Array(entries) = value else {
                return Err(error(&here, "expected array"));
            };
            let slot = dst
                .entry(key.clone())
                .or_insert_with(|| Value::Array(Vec::new()));
            let node = children
                .entry(key)
                .or_insert_with(|| Prov::Arr(layer, Vec::new()));
            let (Value::Array(items), Prov::Arr(arr_owner, arr_prov)) = (slot, node) else {
                return Err(error(&here, "expected array"));
            };
            *arr_owner = layer;
            merge_keyed(items, arr_prov, entries, layer, &here)?;
            continue;
        }
        reject_null(&value, &here)?;
        if let (Some(Value::Object(existing)), Value::Object(patch)) = (dst.get_mut(&key), &value) {
            let node = children.get_mut(&key).expect("provenance mirrors value");
            merge_object(existing, node, patch.clone(), layer, &here, false)?;
        } else {
            children.insert(key.clone(), Prov::of(&value, layer));
            dst.insert(key, value);
        }
    }
    Ok(())
}

fn merge_keyed(
    items: &mut Vec<Value>,
    prov: &mut Vec<Prov>,
    entries: Vec<Value>,
    layer: usize,
    path: &str,
) -> Result<(), Error> {
    let mut seen = HashSet::new();
    for (i, entry) in entries.into_iter().enumerate() {
        let here = format!("{path}[{i}]");
        let Value::Object(mut patch) = entry else {
            return Err(error(&here, "expected object"));
        };
        let Some(id) = patch.get("id").and_then(Value::as_str).map(str::to_owned) else {
            return Err(error(&format!("{here}.id"), "expected string id"));
        };
        check(
            seen.insert(id.clone()),
            &format!("{here}.id"),
            "duplicate id in layer",
        )?;
        let position = items
            .iter()
            .position(|v| v.get("id").and_then(Value::as_str) == Some(id.as_str()));
        if let Some(remove) = patch.remove("remove") {
            check(
                remove == Value::Bool(true),
                &format!("{here}.remove"),
                "expected true",
            )?;
            check(patch.len() == 1, &here, "a removal may only name the id")?;
            let Some(at) = position else {
                return Err(error(&format!("{here}.id"), "cannot remove unknown id"));
            };
            items.remove(at);
            prov.remove(at);
            continue;
        }
        let value = Value::Object(patch);
        reject_null(&value, &here)?;
        match position {
            Some(at) => {
                let (Value::Object(existing), Value::Object(patch)) = (&mut items[at], value)
                else {
                    return Err(error(&here, "expected object"));
                };
                merge_object(existing, &mut prov[at], patch, layer, &here, false)?;
            }
            None => {
                prov.push(Prov::of(&value, layer));
                items.push(value);
            }
        }
    }
    Ok(())
}

fn reject_null(value: &Value, path: &str) -> Result<(), Error> {
    match value {
        Value::Null => Err(error(
            path,
            "null is not allowed; use remove or omit the field",
        )),
        Value::Array(a) => a
            .iter()
            .enumerate()
            .try_for_each(|(i, v)| reject_null(v, &format!("{path}[{i}]"))),
        Value::Object(m) => m
            .iter()
            .try_for_each(|(k, v)| reject_null(v, &join(path, k))),
        _ => Ok(()),
    }
}

/// Change detection for a merged baseline (not a security hash): FNV-1a 64 over canonical JSON
/// with keys sorted by byte order, independent of serde_json's map ordering features.
pub fn digest(value: &Value) -> String {
    fn write(v: &Value, out: &mut String) {
        match v {
            Value::Object(m) => {
                let mut keys: Vec<&String> = m.keys().collect();
                keys.sort();
                out.push('{');
                for (i, k) in keys.into_iter().enumerate() {
                    if i > 0 {
                        out.push(',');
                    }
                    out.push_str(&Value::String(k.clone()).to_string());
                    out.push(':');
                    write(&m[k], out);
                }
                out.push('}');
            }
            Value::Array(a) => {
                out.push('[');
                for (i, item) in a.iter().enumerate() {
                    if i > 0 {
                        out.push(',');
                    }
                    write(item, out);
                }
                out.push(']');
            }
            other => out.push_str(&other.to_string()),
        }
    }
    let mut text = String::new();
    write(value, &mut text);
    let hash = text.bytes().fold(0xcbf2_9ce4_8422_2325_u64, |h, b| {
        (h ^ u64::from(b)).wrapping_mul(0x0000_0100_0000_01b3)
    });
    format!("fnv1a64:{hash:016x}")
}

/// A JSON value whose objects must not repeat a key.
struct Strict(Value);
impl<'de> Deserialize<'de> for Strict {
    fn deserialize<D: Deserializer<'de>>(d: D) -> Result<Self, D::Error> {
        d.deserialize_any(StrictVisitor).map(Strict)
    }
}
struct StrictVisitor;
impl<'de> Visitor<'de> for StrictVisitor {
    type Value = Value;
    fn expecting(&self, f: &mut fmt::Formatter) -> fmt::Result {
        f.write_str("a JSON value")
    }
    fn visit_bool<E>(self, v: bool) -> Result<Value, E> {
        Ok(v.into())
    }
    fn visit_i64<E>(self, v: i64) -> Result<Value, E> {
        Ok(v.into())
    }
    fn visit_u64<E>(self, v: u64) -> Result<Value, E> {
        Ok(v.into())
    }
    fn visit_f64<E: de::Error>(self, v: f64) -> Result<Value, E> {
        serde_json::Number::from_f64(v)
            .map(Value::Number)
            .ok_or_else(|| E::custom("non-finite number"))
    }
    fn visit_str<E>(self, v: &str) -> Result<Value, E> {
        Ok(v.into())
    }
    fn visit_string<E>(self, v: String) -> Result<Value, E> {
        Ok(v.into())
    }
    fn visit_unit<E>(self) -> Result<Value, E> {
        Ok(Value::Null)
    }
    fn visit_seq<A: SeqAccess<'de>>(self, mut seq: A) -> Result<Value, A::Error> {
        let mut out = Vec::new();
        while let Some(Strict(v)) = seq.next_element()? {
            out.push(v);
        }
        Ok(Value::Array(out))
    }
    fn visit_map<A: MapAccess<'de>>(self, mut map: A) -> Result<Value, A::Error> {
        let mut out = Map::new();
        while let Some(key) = map.next_key::<String>()? {
            if out.contains_key(&key) {
                return Err(de::Error::custom(format!("duplicate field `{key}`")));
            }
            let Strict(v) = map.next_value()?;
            out.insert(key, v);
        }
        Ok(Value::Object(out))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    const DEMO: &str = include_str!("../../../../profiles/demo/base.json");
    const SCALED: &str = include_str!("../../../../profiles/demo/scaled.json");

    fn doc<'a>(name: &'a str, bytes: &'a [u8]) -> Document<'a> {
        Document { name, bytes }
    }
    fn child(extra: Value) -> Vec<u8> {
        let mut v = json!({"schemaVersion": 2, "id": "child", "extends": "demo"});
        v.as_object_mut()
            .unwrap()
            .extend(extra.as_object().unwrap().clone());
        v.to_string().into_bytes()
    }
    fn resolve_child(extra: Value) -> Result<Resolved, Error> {
        let c = child(extra);
        resolve(
            &[doc("demo.json", DEMO.as_bytes()), doc("child.json", &c)],
            "child",
            None,
        )
    }

    #[test]
    fn tracked_demo_layers_resolve() {
        let catalog = [
            doc("demo/base.json", DEMO.as_bytes()),
            doc("demo/scaled.json", SCALED.as_bytes()),
        ];
        let base = resolve(&catalog, "demo", None).unwrap();
        assert_eq!(base.chain, ["demo/base.json"]);
        let scaled = resolve(&catalog, "demo-scaled", None).unwrap();
        assert_eq!(scaled.chain, ["demo/base.json", "demo/scaled.json"]);
        assert_eq!(scaled.profile.id, "demo-scaled");
        assert!(scaled.profile.detectors.iter().all(|d| !d.enabled));
        assert_ne!(base.base_digest, scaled.base_digest);
    }

    #[test]
    fn merge_by_id_keeps_order_appends_and_removes() {
        let r = resolve_child(json!({
            "reference": {"uiScalePercent": 125},
            "anchors": [{"id": "extra", "x": 1, "y": 2, "rgb": [9, 9, 9], "tolerance": 1}],
            "regions": [
                {"id": "meter", "width": 100, "anchors": ["panel.corner", "extra"]},
                {"id": "second", "x": 0, "y": 0, "width": 4, "height": 4, "anchors": ["extra"]}
            ],
            "detectors": [{"id": "meter.value", "threshold": 200}]
        }))
        .unwrap();
        let p = &r.profile;
        assert_eq!(p.id, "child");
        assert_eq!(
            (p.reference.width, p.reference.ui_scale_percent),
            (1920, 125)
        );
        let ids: Vec<_> = p.regions.iter().map(|f| f.id.as_str()).collect();
        assert_eq!(ids, ["meter", "second"]);
        assert_eq!((p.regions[0].x, p.regions[0].width), (84, 100));
        assert_eq!(p.regions[0].anchors, ["panel.corner", "extra"]);
        assert_eq!(
            (p.detectors[0].threshold, p.detectors[0].hysteresis),
            (200, 5)
        );

        let r = resolve_child(json!({
            "regions": [{"id": "spare", "x": 0, "y": 0, "width": 4, "height": 4, "anchors": ["panel.corner"]}],
            "detectors": [
                {"id": "meter.value", "remove": true},
                {"id": "spare.value", "kind": "ocrNumber", "region": "spare", "unit": "count", "enabled": false,
                 "confidenceFloorBp": 0, "staleAfterMs": 500, "threshold": 1, "hysteresis": 1}
            ]
        }))
        .unwrap();
        let ids: Vec<_> = r.profile.detectors.iter().map(|d| d.id.as_str()).collect();
        assert_eq!(ids, ["spare.value"]);
    }

    #[test]
    fn result_is_independent_of_catalog_order() {
        let c = child(json!({"pollIntervalMs": 250}));
        let a = [doc("demo.json", DEMO.as_bytes()), doc("child.json", &c)];
        let b = [doc("child.json", &c), doc("demo.json", DEMO.as_bytes())];
        let (x, y) = (
            resolve(&a, "child", None).unwrap(),
            resolve(&b, "child", None).unwrap(),
        );
        assert_eq!(x.base_digest, y.base_digest);
        assert_eq!(format!("{:?}", x.profile), format!("{:?}", y.profile));
        assert_eq!(x.profile.poll_interval_ms, 250);
    }

    #[test]
    fn errors_name_the_field_and_the_layer_that_set_it() {
        let e = resolve_child(json!({"regions": [{"id": "meter", "width": 5000}]})).unwrap_err();
        assert_eq!(
            (e.path.as_str(), e.source.as_deref()),
            ("regions[0].width", Some("child.json"))
        );
        let e = resolve_child(json!({"pollIntervalMs": 2000})).unwrap_err();
        assert_eq!(
            (e.path.as_str(), e.source.as_deref()),
            ("detectors[0].staleAfterMs", Some("demo.json"))
        );
        let e = resolve_child(json!({"detectors": [{"id": "meter.value", "action": true}]}))
            .unwrap_err();
        assert_eq!(e.source.as_deref(), Some("child.json"));
        assert!(e.message.contains("action"));
        let e = resolve_child(json!({"regions": [{"id": "meter", "anchors": ["missing"]}]}))
            .unwrap_err();
        assert_eq!(
            (e.path.as_str(), e.source.as_deref()),
            ("regions[0].anchors[0]", Some("child.json"))
        );
    }

    #[test]
    fn malformed_layers_fail_closed() {
        for (extra, path) in [
            (json!({"pollIntervalMs": null}), "pollIntervalMs"),
            (json!({"reference": {"width": null}}), "reference.width"),
            (
                json!({"detectors": [{"id": "meter.value", "remove": false}]}),
                "detectors[0].remove",
            ),
            (
                json!({"detectors": [{"id": "meter.value", "remove": true, "enabled": true}]}),
                "detectors[0]",
            ),
            (
                json!({"detectors": [{"id": "nope", "remove": true}]}),
                "detectors[0].id",
            ),
            (
                json!({"detectors": [{"id": "x"}, {"id": "x"}]}),
                "detectors[1].id",
            ),
            (json!({"regions": [{"x": 1}]}), "regions[0].id"),
            (json!({"regions": {"id": "meter"}}), "regions"),
            (json!({"extends": 7}), "extends"),
        ] {
            let e = resolve_child(extra.clone()).unwrap_err();
            assert_eq!(e.path, path, "{extra}");
            assert_eq!(e.source.as_deref(), Some("child.json"), "{extra}");
        }
        let dup = br#"{"schemaVersion":2,"id":"child","extends":"demo","pollIntervalMs":1,"pollIntervalMs":2}"#;
        let e = resolve(
            &[doc("demo.json", DEMO.as_bytes()), doc("child.json", dup)],
            "child",
            None,
        )
        .unwrap_err();
        assert!(e.message.contains("duplicate"), "{e:?}");
        let v1 = br#"{"schemaVersion":1,"id":"child","extends":"demo"}"#;
        let e = resolve(
            &[doc("demo.json", DEMO.as_bytes()), doc("child.json", v1)],
            "child",
            None,
        )
        .unwrap_err();
        assert_eq!(e.path, "schemaVersion");
    }

    #[test]
    fn chains_are_bounded_unambiguous_and_acyclic() {
        let layer = |id: &str, parent: &str| {
            format!(r#"{{"schemaVersion":2,"id":"{id}","extends":"{parent}"}}"#).into_bytes()
        };
        let (a, b) = (layer("a", "b"), layer("b", "a"));
        let e = resolve(&[doc("a.json", &a), doc("b.json", &b)], "a", None).unwrap_err();
        assert_eq!(
            (e.path.as_str(), e.message.as_str()),
            ("extends", "inheritance cycle")
        );
        let me = layer("a", "a");
        assert!(resolve(&[doc("a.json", &me)], "a", None).is_err());
        let orphan = layer("a", "missing");
        let e = resolve(&[doc("a.json", &orphan)], "a", None).unwrap_err();
        assert_eq!(
            (e.path.as_str(), e.source.as_deref()),
            ("extends", Some("a.json"))
        );
        let again = DEMO.replace("\"id\": \"demo\"", "\"id\": \"demo\" ");
        let e = resolve(
            &[
                doc("one.json", DEMO.as_bytes()),
                doc("two.json", again.as_bytes()),
            ],
            "demo",
            None,
        )
        .unwrap_err();
        assert!(e.message.contains("more than once"));

        let mut docs = vec![(
            "l0".to_owned(),
            DEMO.replace("\"demo\"", "\"l0\"").into_bytes(),
        )];
        for i in 1..=MAX_DEPTH {
            docs.push((
                format!("l{i}"),
                layer(&format!("l{i}"), &format!("l{}", i - 1)),
            ));
        }
        let catalog: Vec<_> = docs.iter().map(|(n, b)| doc(n, b)).collect();
        assert!(resolve(&catalog, &format!("l{}", MAX_DEPTH - 1), None).is_ok());
        let e = resolve(&catalog, &format!("l{MAX_DEPTH}"), None).unwrap_err();
        assert!(e.message.contains("deeper"));
    }

    #[test]
    fn unrelated_broken_documents_do_not_block_resolution() {
        let broken = b"{not json";
        let catalog = [
            doc("broken.json", broken),
            doc("demo.json", DEMO.as_bytes()),
        ];
        assert!(resolve(&catalog, "demo", None).is_ok());
        let e = resolve(&catalog, "other", None).unwrap_err();
        assert_eq!(e.source.as_deref(), Some("broken.json"));
    }

    #[test]
    fn local_overrides_are_pinned_to_the_baseline() {
        let catalog = [doc("demo.json", DEMO.as_bytes())];
        let base = resolve(&catalog, "demo", None).unwrap();
        let local = |overrides: Value, extra: Value| {
            let mut v = json!({"schemaVersion": 2, "overrides": overrides});
            v.as_object_mut()
                .unwrap()
                .extend(extra.as_object().unwrap().clone());
            v.to_string().into_bytes()
        };
        let good = local(
            json!({"id": "demo", "digest": base.base_digest}),
            json!({"regions": [{"id": "meter", "x": 90}], "detectors": [{"id": "meter.value", "enabled": true}]}),
        );
        let r = resolve(&catalog, "demo", Some(&doc("local/demo.json", &good))).unwrap();
        assert_eq!(r.chain, ["demo.json", "local/demo.json"]);
        assert_eq!(r.profile.regions[0].x, 90);
        assert!(r.profile.detectors[0].enabled);
        assert_eq!(r.base_digest, base.base_digest);
        // The baseline itself is untouched.
        assert_eq!(
            resolve(&catalog, "demo", None).unwrap().profile.regions[0].x,
            84
        );

        let edited = DEMO.replace("\"pollIntervalMs\": 500", "\"pollIntervalMs\": 400");
        let changed = [doc("demo.json", edited.as_bytes())];
        let e = resolve(&changed, "demo", Some(&doc("local/demo.json", &good))).unwrap_err();
        assert_eq!(
            (e.path.as_str(), e.source.as_deref()),
            ("overrides.digest", Some("local/demo.json"))
        );

        for (overrides, extra, path) in [
            (
                json!({"id": "other", "digest": base.base_digest}),
                json!({}),
                "overrides.id",
            ),
            (
                json!({"id": "demo", "digest": base.base_digest, "x": 1}),
                json!({}),
                "overrides.x",
            ),
            (
                json!({"id": "demo", "digest": base.base_digest}),
                json!({"id": "demo"}),
                "id",
            ),
            (
                json!({"id": "demo", "digest": base.base_digest}),
                json!({"extends": "demo"}),
                "extends",
            ),
            (
                json!({"id": "demo", "digest": base.base_digest}),
                json!({"regions": [{"id": "meter", "width": 0}]}),
                "regions[0].width",
            ),
        ] {
            let bytes = local(overrides, extra);
            let e = resolve(&catalog, "demo", Some(&doc("local/demo.json", &bytes))).unwrap_err();
            assert_eq!(
                (e.path.as_str(), e.source.as_deref()),
                (path, Some("local/demo.json"))
            );
        }
    }

    /// P04.04 rule: every tracked profile resolves and ships with all detectors disabled.
    #[test]
    fn tracked_profiles_resolve_with_detectors_disabled() {
        let root = std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("../../profiles");
        let mut files = Vec::new();
        let mut stack = vec![root.clone()];
        while let Some(dir) = stack.pop() {
            for entry in std::fs::read_dir(dir).unwrap() {
                let path = entry.unwrap().path();
                if path.is_dir() {
                    stack.push(path);
                } else if path.extension().is_some_and(|e| e == "json")
                    && !path.to_string_lossy().ends_with(".schema.json")
                {
                    let name = path
                        .strip_prefix(&root)
                        .unwrap()
                        .to_string_lossy()
                        .replace('\\', "/");
                    files.push((name, std::fs::read(&path).unwrap()));
                }
            }
        }
        files.sort();
        let catalog: Vec<_> = files.iter().map(|(n, b)| doc(n, b)).collect();
        let mut ids = Vec::new();
        for (name, bytes) in &files {
            let root: Value = serde_json::from_slice(bytes).unwrap();
            let id = root["id"]
                .as_str()
                .unwrap_or_else(|| panic!("{name}: no id"));
            let r = resolve(&catalog, id, None).unwrap_or_else(|e| panic!("{name}: {e:?}"));
            assert!(
                r.profile.detectors.iter().all(|d| !d.enabled),
                "{name}: tracked profiles must not enable detectors"
            );
            ids.push(id.to_owned());
        }
        for required in ["demo", "demo-scaled", "starter"] {
            assert!(
                ids.iter().any(|i| i == required),
                "missing tracked profile {required}"
            );
        }
    }

    #[test]
    fn digest_is_canonical() {
        let a: Value = serde_json::from_str(r#"{"b":[1,{"y":2,"x":"é"}],"a":true}"#).unwrap();
        let b: Value =
            serde_json::from_str(r#"{ "a": true, "b": [1, {"x": "é", "y": 2}] }"#).unwrap();
        assert_eq!(digest(&a), digest(&b));
        assert_ne!(
            digest(&a),
            digest(&json!({"a": true, "b": [{"x": "é", "y": 2}, 1]}))
        );
        assert_eq!(digest(&a).len(), "fnv1a64:".len() + 16);
    }
}
