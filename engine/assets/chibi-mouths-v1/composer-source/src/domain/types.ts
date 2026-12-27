export type EntityType =
  | "character"
  | "monster"
  | "animal"
  | "item"
  | "static_object"
  | "animation_pack";

export type SkeletonFamilyId =
  | "chibi_token_v1"
  | "humanoid_topdown_v1"
  | "humanoid_side_v1"
  | "quadruped_side_v1"
  | "bird_side_v1"
  | "humanoid_monster_v1"
  | "siege_static_v1"
  | "custom_2d_v1";

export type ViewProfile =
  | "topdown_45"
  | "isometric_34"
  | "side_view"
  | "front_view"
  | "static";

export type FacingPolicy =
  | "profile_mirror"
  | "directional_4"
  | "directional_5"
  | "directional_8";

export type ViewKey =
  | "south"
  | "south_east"
  | "east"
  | "north_east"
  | "north"
  | "north_west"
  | "west"
  | "south_west";

export type RigFamilyId =
  | SkeletonFamilyId
  | "biped_profile_v1"
  | "biped_directional_v1"
  | "quadruped_profile_v1"
  | "quadruped_directional_v1"
  | "serpent_profile_v1"
  | "serpent_directional_v1"
  | "dragon_directional_v1"
  | "centaur_directional_v1";

export type LayerMask = "full_body" | "upper_body" | "lower_body" | "additive";

export type ShadingMode = "flat" | "cel" | "textured";

export type EyeStyle = "simple" | "round_kawaii" | "angular_intense" | "hollow";

export type LicenseType =
  | "cc0"
  | "cc_by"
  | "cc_by_sa"
  | "proprietary"
  | "royalty_free";

export type ItemCategory =
  | "head_cover"
  | "hair"
  | "face"
  | "neck"
  | "torso"
  | "arms"
  | "hands"
  | "waist"
  | "legs"
  | "feet"
  | "cloak"
  | "weapon_main"
  | "weapon_off"
  | "shield"
  | "ring"
  | "amulet"
  | "eyes"
  | "beard"
  | "creature_horn"
  | "creature_wing"
  | "creature_tail"
  | "creature_saddle"
  | "creature_pack"
  | "creature_shell"
  | "static_part";

export type CoordinateMode = "bone_local" | "legacy_full_frame";

// ── Matrix / bounds ───────────────────────────────────────────────────────────

/**
 * 2-D affine matrix: [a, b, c, d, tx, ty]  (CSS / Fabric.js convention)
 * x' = a·x + c·y + tx,  y' = b·x + d·y + ty
 */
export type Matrix2D = [number, number, number, number, number, number];

export interface AABB {
  minX: number;
  minY: number;
  maxX: number;
  maxY: number;
}

// ── Visual metrics & pivot ────────────────────────────────────────────────────

/**
 * Dimensions derived from an imported SVG.
 * viewBox* = raw SVG viewBox values.
 * visual* = actual content bounds within the viewBox (padding stripped where possible).
 * All values in SVG local / viewBox coordinate units.
 */
export interface VectorAssetMetrics {
  viewBoxX:      number;
  viewBoxY:      number;
  viewBoxWidth:  number;
  viewBoxHeight: number;
  visualMinX:    number;
  visualMinY:    number;
  visualWidth:   number;
  visualHeight:  number;
}

/**
 * Pivot point in local content coordinate units (NOT 0-1 fractions).
 * For a visual imported at viewBox 0 0 64 64 with preset "center":
 *   pivot = { x: 32, y: 32, preset: "center" }
 */
export interface Pivot {
  x:      number;
  y:      number;
  preset: "center" | "feet" | "custom";
}

// ── Local transform ───────────────────────────────────────────────────────────

/**
 * Position/rotation/scale of a visual in its parent bone's coordinate space.
 * Units: template units.  Rotation: degrees.
 */
export interface LocalTransform {
  x:       number;
  y:       number;
  rotation: number;
  scaleX:  number;
  scaleY:  number;
}

// ── Entity-level visual (full-vector or assembled SVG body) ───────────────────

/**
 * A visual attached to a specific bone.
 * Full-vector imports use boneId = "root".
 * After "Convert to Rigged", each part has its own boneId.
 *
 * Never placed in entity.slots — entity.visuals is its home.
 */
export interface EntityVisual {
  id:             string;
  bodyPartId?:    string;
  bodyView?: "front" | "side";
  svgData?: string;
  content?: VisualContent;
  /** Bone this visual follows.  "root" for monolithic full-vector imports. */
  boneId:         string;
  metrics:        VectorAssetMetrics;
  pivot:          Pivot;
  localTransform: LocalTransform;
  zIndex:         number;
  source?:        ImportedAssetSource;
  editorDocumentId?: string | null;
}

// ── Item part (single rigid piece of multi-bone equipment) ────────────────────

/**
 * One rigid piece of an equipment item that attaches to a specific bone.
 *
 * Examples:
 *   boots   → { boot_l → foot_l, boot_r → foot_r }
 *   pants   → { waist → pelvis, thigh_l → hip_l, ... }
 *   armor   → { chest → chest, shoulder_l → shoulder_l, ... }
 *
 * legacy_full_frame: the part uses a viewBox-sized full-frame overlay (v1.x compat).
 */
export interface ItemPart {
  rangedMotion?: import("@/lib/rangedAttachment").RangedMotion;
  visibleInClips?: string[];
  /** Body silhouettes that cover this rigid part even when it is in front of the head. */
  occludedByBones?: string[];
  /** Depth owner can differ from the bone that physically carries the attachment. */
  depthBinding?: { boneId: string; nearSlot: DepthSlot; farSlot: DepthSlot };
  mesh?: SkinMesh;
  dynamicLine?: {
    kind?: "string" | "arrow";
    pathId: string; targetBoneId: string; clipId: string;
    start: {x:number;y:number}; end: {x:number;y:number};
    attachMs: number; releaseMs: number; settleMs: number;
  };
  id:             string;
  boneId:         string;
  svgData?: string;
  content?: VisualContent;
  metrics:        VectorAssetMetrics;
  pivot:          Pivot;
  localTransform: LocalTransform;
  coordinateMode: CoordinateMode;
  zOffset:        number;
  source?:        ImportedAssetSource;
  editorDocumentId?: string | null;
}

/** Vector mesh in skeleton setup coordinates. Matrices map bone local to setup space. */
export interface SkinMesh {
  vertices: { x: number; y: number; weights: { boneId: string; weight: number }[] }[];
  bindMatrices: Record<string, Matrix2D>;
  triangles: number[];
  paths: { indices: number[]; closed: boolean; smooth: boolean; fill: string; stroke: string; strokeWidth: number }[];
}

export type AssetSourceFormat = "svg" | "png" | "webp" | "jpeg";

export interface ImportedAssetSource {
  format: AssetSourceFormat;
  name: string;
  originalFileName: string;
  mimeType: string;
  dataUri?: string;
}

export interface BodyMorphValues {
  headSize: number;
  neckLength: number;
  torsoHeight: number;
  torsoWidth: number;
  armLength: number;
  forearmLength: number;
  handSize: number;
  legLength: number;
  shinLength: number;
  footSize: number;
  pelvisWidth: number;
  overallHeightScale: number;
}

export type BodyMorphRegionId = "head" | "torso" | "arms" | "legs" | "global";
export type BodyAuthoringIntent = "morph" | "inspect" | "preview";
export type BodyAuthoringViewportMode = "full_body" | "focus_region";

export type FaceFeatureKey = "eyes" | "mouth" | "brows" | "beard" | "hair";

export interface CharacterAppearance {
  tokenAge?: "child" | "teen" | "adult" | "elder";
  tokenFace?: { emotion: "auto" | "neutral" | "happy" | "angry" | "sad" | "surprised" | "pain" | "disgust"; blink: boolean; mouthMotion: boolean; showMouth?:boolean; mouthPose?:import('@/data/chibiMouths').MouthPose|'auto' };
  view?: "front" | "right" | "left";
  projection?: "profile" | "authored";
  sex: "male" | "female";
  slimness: number;
  muscle: number;
  fat: number;
  nose: "none" | "button" | "small" | "straight" | "pointed" | "rounded" | "broad" | "upturned" | "aquiline" | "soft_round" | "delicate_bridge" | "roman" | "flat_wide" | "heart_tip" | "long_bridge" | "painted_nose";
  noseArtwork?: {content: VisualContent; bounds: AABB};
  freckles: boolean;
  freckleStyle?: "light" | "nose" | "dense" | "full";
  freckleIntensity?: number;
  mole: boolean;
  scar: "none" | "cheek" | "brow" | "eye" | "cross" | "lip" | "temple" | "claw" | "long";
}
export type FaceOverlayRole = "base" | "line" | "detail" | "shadow" | "highlight";
export type SpriteEditorSymmetryMode = "none" | "mirror_x";
export type FaceAuthoringTool = "select" | "pencil" | "closed-pencil" | "fill" | "eraser";
export type FaceCanvasFocusMode = "document" | "head";
export type SpriteEditorPaintTarget = "fill" | "stroke" | "both";
export type FaceAuthoringWorkflowMode = "feature" | "overlay";

export interface BodyAuthoringState {
  focusRegion: BodyMorphRegionId;
  activeBoneId?: string | null;
  activeSlotId?: string | null;
  intent?: BodyAuthoringIntent;
  viewportMode?: BodyAuthoringViewportMode;
  regionPresetIds?: Partial<Record<BodyMorphRegionId, string | null>>;
  activePoseBoneId?: string | null;
}

export interface FaceFeatureTransform {
  x: number;
  y: number;
  rotation: number;
  scaleX: number;
  scaleY: number;
}

export interface FaceFeatureConfig {
  content?: VisualContent;
  artworkBounds?: AABB;
  eyeOpenness?: number;
  blink?: { enabled: boolean; intervalMs: number; durationMs: number };
  mouthOpenness?: number;
  mouthMotion?: { enabled: boolean; periodMs: number };
  presetId: string;
  color: string;
  visible: boolean;
  transform: FaceFeatureTransform;
}

export interface FaceOverlay {
  id: string;
  name: string;
  featureTag?: "generic" | "eyes" | "mouth" | "brows" | "beard" | "hair";
  overlayRole?: FaceOverlayRole;
  symmetryMode?: SpriteEditorSymmetryMode;
  paintTarget?: SpriteEditorPaintTarget;
  svgData?: string;
  content?: VisualContent;
  zOffset: number;
  pivot: Pivot;
  metrics: VectorAssetMetrics;
  localTransform: LocalTransform;
  source?: ImportedAssetSource;
  editorDocumentId?: string | null;
}

export interface FaceCustomization {
  eyes: FaceFeatureConfig;
  mouth: FaceFeatureConfig;
  brows: FaceFeatureConfig;
  beard: FaceFeatureConfig;
  hair: FaceFeatureConfig;
  overlays: FaceOverlay[];
}

export interface FaceAuthoringState {
  activeFeatureKey: FaceFeatureKey | "generic" | null;
  overlayFilter: FaceFeatureKey | "generic" | "all";
  selectedOverlayId?: string | null;
  activeBoneId?: string | null;
  activeSlotId?: string | null;
  workflowMode?: FaceAuthoringWorkflowMode;
  draftOverlayRole?: FaceOverlayRole;
  draftPaintTarget?: SpriteEditorPaintTarget;
  draftSymmetryMode?: SpriteEditorSymmetryMode;
  overlayRoleFilter?: FaceOverlayRole | "all";
  paintTargetFilter?: SpriteEditorPaintTarget | "all";
  overlayGrouping?: "feature" | "feature_role" | "feature_role_paint";
  drawMode?: FaceAuthoringTool | null;
  focusMode?: FaceCanvasFocusMode;
}

export interface DualGripConfig {
  enabled: boolean;
  mainGrip: { x: number; y: number };
  offHandGrip?: { x: number; y: number };
}

export type SpriteEditorShapeType = "rect" | "ellipse" | "path";

export interface SpriteEditorShape {
  id: string;
  type: SpriteEditorShapeType;
  x: number;
  y: number;
  width: number;
  height: number;
  rotation: number;
  fill: string;
  stroke: string;
  strokeWidth: number;
  pathData?: string;
}

export interface VisualAsset {
  id: string; name: string; mimeType: "image/png" | "image/webp" | "image/jpeg";
  width: number; height: number; dataUri: string;
}
export type VisualContent =
  | { kind: "vector"; svgData: string }
  | { kind: "raster"; assetId: string }
  | { kind: "document"; documentId: string; nodeId?: string }
  | { kind: "composite"; width: number; height: number; children: { content: VisualContent; matrix: Matrix2D; opacity: number }[] };
export interface VisualMesh {
  vertices: { x: number; y: number; u: number; v: number; weights: { boneId: string; weight: number }[] }[];
  triangles: number[]; bindMatrices: Record<string, Matrix2D>;
  manualMesh?: boolean; manualWeights?: boolean; quality: "low" | "medium" | "high";
}
export type RigBinding = { mode: "rigid"; boneId: string; bindMatrix: Matrix2D; setupMatrix?: Matrix2D }
  | { mode: "weighted"; boneId: string; mesh: VisualMesh; bindMatrix: Matrix2D; setupMatrix?: Matrix2D };

export interface SpriteEditorLayer {
  anatomicalOwner?: string;
  depthBinding?: ItemPart["depthBinding"];
  kind?: "vector" | "raster" | "group";
  parentId?: string | null;
  assetId?: string;
  transform?: LocalTransform;
  binding?: RigBinding;
  sourceSvg?: string;
  savedMesh?: VisualMesh;
  sampling?: "smooth" | "pixel";
  id: string;
  name: string;
  visible: boolean;
  locked?: boolean;
  opacity?: number;
  zIndex: number;
  shapes: SpriteEditorShape[];
}

export interface SpriteEditorDocument {
  studioArtwork?: boolean;
  studioEntityId?: string;
  sampling?: "smooth" | "pixel";
  id: string;
  name: string;
  width: number;
  height: number;
  pivot: Pivot;
  dualGrip?: DualGripConfig;
  referenceAsset?: ImportedAssetSource | null;
  tracingAsset?: ImportedAssetSource | null;
  tracingOpacity?: number;
  tracingVisible?: boolean;
  tracingTransform?: { x: number; y: number; scale: number; rotation?: number };
  layers: SpriteEditorLayer[];
  authoringHint?: {
    preserveFrame?: boolean;
    faceFeatureKey?: FaceFeatureKey | "generic";
    faceOverlayRole?: FaceOverlayRole;
    symmetryMode?: SpriteEditorSymmetryMode;
    paintTarget?: SpriteEditorPaintTarget;
    paintToolPreset?: "vector_brush" | "shape_stamp";
    bodyMorphPresetId?: string | null;
    assetCategory?: string;
    mannequinOverlay?: "none" | "hand_1h" | "hand_2h" | "head" | "body" | "legs" | "full_rig" | "scale_human";
    groundPivot?: { x: number; y: number };
    gridMode?: "none" | "pixel" | "ortho" | "iso";
  };
  target: {
    kind: "item-part" | "face-overlay" | "entity-visual" | "static-prop" | "world-object";
    entityId?: string;
    itemId?: string;
    partId?: string;
    overlayId?: string;
    visualId?: string;
    propId?: string;
  };
  updatedAt: number;
}

// ── Evaluated visual (output of evaluationPipeline) ──────────────────────────

/**
 * A fully-resolved visual layer ready for rendering by any renderer.
 *
 * worldMatrix encodes the complete transform chain:
 *   entityRootTransform × boneWorldMatrix × anchorMatrix × attachmentOverrideMatrix
 *   × T(pivotX, pivotY) × localTransform × T(-pivotX, -pivotY)
 *
 * Renderers perform only the final scene→viewport projection:
 *   screenMatrix = viewportMatrix × worldMatrix
 * They must NOT re-compute bone transforms or apply their own skelScale.
 */
export type VisualSourceKind = "item-part" | "bone-part" | "entity-visual" | "base-layer";

export interface EvaluatedVisual {
  /** Immutable, non-recursive body silhouettes used as local alpha cutouts. */
  occlusionMasks?: EvaluatedVisual[];
  depthBinding?: ItemPart["depthBinding"];
  /** Immutable resource snapshot for asynchronous render/export. */
  assetResources?: Record<string, VisualAsset>;
  surface?: { sourceWidth: number; sourceHeight: number; clipToMesh?: boolean; vertices: { x: number; y: number; u: number; v: number; weights?: {boneId:string;weight:number}[] }[]; triangles: number[] };
  tint?: string;
  opacity?: number;
  sampling?: "smooth" | "pixel";
  id:           string;
  svgData?: string;
  content?: VisualContent;
  zIndex:       number;
  /** SVG fitting policy used by rasterizers. */
  svgFitMode?:  "legacy_full_frame" | "v2_vector";
  /** Full world matrix in template/scene units. */
  worldMatrix:  Matrix2D;
  /** Content bounds in local (pre-transform) space, template units. */
  localBounds:  AABB;
  /** World-space AABB (4-corner transform of localBounds through worldMatrix). */
  worldBounds:  AABB;
  /** M1-E3B selection model — how this visual was produced. */
  sourceKind?:     VisualSourceKind;
  slotId?:         string;
  itemId?:         string;
  partId?:         string;
  entityVisualId?: string;
  boneId?:         string;
  /** True only for anatomical body artwork, including user replacements. */
  anatomicalBody?: boolean;
  renderDepth?: { slot: DepthSlot; role?: "near" | "far"; segment?: "upperArm" | "forearm" | "hand";
    boneId?: string; depthBoneId?: string; source: "default" | "clip" | "binding"; occlusion: "behindBody" | "none" };
}

// ── Canvas editor types (M1-E3B) ──────────────────────────────────────────────

export type CanvasMode =
  | "select"
  | "edit-attachment"
  | "edit-template-slots";

export type EditorSelection =
  | { kind: "none" }
  | { kind: "template-slot";  templateId: string; slotId: string }
  | { kind: "anchor";         templateId: string; boneId: string; anchorId: string }
  | { kind: "equipped-item";  entityId: string; slotId: string; itemId: string }
  | { kind: "item-part";      entityId: string; slotId: string; itemId: string; partId: string }
  | { kind: "face-overlay";   entityId: string; overlayId: string; featureKey: FaceFeatureKey | "generic"; slotId: string | null }
  | { kind: "bone";           entityId: string; boneId: string }
  | { kind: "entity-visual";  entityId: string; visualId: string };

export interface ItemFitProfile {
  id: string;
  fitProfile: string;
  templateId:     string;
  family?:        string;
  slotId:         string;
  partTransforms: Record<string, LocalTransform>;
  anchorOverrides?: Record<string, string>;
}

// ── Existing domain types (unchanged below) ───────────────────────────────────

export interface PaletteTokens {
  skin: string;
  hair: string;
  primaryCloth: string;
  secondaryCloth: string;
  metal: string;
  accent: string;
  outline: string;
  shadow: string;
}

export interface BoneTransform {
  tx: number;
  ty: number;
  rotation: number;
  scaleX: number;
  scaleY: number;
}

export interface Bone {
  id: string;
  name: string;
  parentId: string | null;
  restPose: BoneTransform;
  length: number;
}

export interface SlotDef {
  id: string;
  name: string;
  boneId: string;
  zIndex: number;
  allowedCategories: ItemCategory[];
  required: boolean;
  defaultItemId: string | null;
  /** Optional built-in anchor used when the slot has no per-item/per-entity override. */
  defaultAnchorId?: string;
  /** Default attachment position relative to the bone. Editable in Edit Template Slots mode. */
  defaultTransform?: LocalTransform;
}

export interface AnchorPoint {
  id: string;
  boneId: string;
  offsetX: number;
  offsetY: number;
  rotation: number;
}

export interface SvgLayer {
  id: string;
  styleSetId: string | null;
  svgData?: string;
  content?: VisualContent;
  paletteChannels: (keyof PaletteTokens)[];
  zOffset: number;
}

/**
 * Per-bone SVG body part (Stage 3 skeletal rendering).
 * When a Template has boneParts, evaluateScene emits bone-local visuals
 * instead of the full-frame baseBodyLayers.
 */
export interface BonePart {
  id:            string;
  boneId:        string;
  svgData?: string;
  content?: VisualContent;
  naturalWidth:  number;
  naturalHeight: number;
  localX:        number;
  localY:        number;
  /** Used as EvaluatedVisual.zIndex — keep negative to stay below slot items */
  zOffset:       number;
  /** Named alternative drawings for this bone's slot, selected by AnimationClip.attachments. */
  attachments?:  Record<string, string | VisualContent>;
  /** Atlas variants share the authored frame/pivot rather than adopting image origin. */
  attachmentFrameMode?: 'preserve';
  /** Each replacement hand drawing can have its own bone-local palm socket. */
  attachmentGrips?: Record<string, { x: number; y: number; rotation?: number }>;
  /** Point attachment in bone coordinates where held items and strings are gripped (palm centre). */
  grip?:         { x: number; y: number };
  gripSocket?:   { x: number; y: number; rotation?: number };
}

export interface TemplateView {
  key: ViewKey;
  viewProfile: ViewProfile;
  mirrorOf?: ViewKey;
  thumbnailSvg?: string;
}

export interface RigFamilyContract {
  id: RigFamilyId;
  anatomy: "biped" | "quadruped" | "serpent" | "dragon" | "centaur";
  facingPolicy: FacingPolicy;
  logicalBoneIds: string[];
  slotIds: string[];
}

export interface Template {
  id: string;
  name: string;
  description: string;
  skeletonFamily: SkeletonFamilyId;
  viewProfile: ViewProfile;
  rigFamilyId?: RigFamilyId;
  defaultFacing?: ViewKey;
  views?: Partial<Record<ViewKey, TemplateView>>;
  entityTypes: EntityType[];
  bones: Bone[];
  slots: SlotDef[];
  anchors: Record<string, AnchorPoint>;
  paletteTokens: PaletteTokens;
  baseBodyLayers: SvgLayer[];
  /**
   * Optional per-bone SVG body parts (Stage 3).
   * When present and non-empty, evaluateScene emits bone-local visuals.
   */
  boneParts?: BonePart[];
  previewWidth: number;
  previewHeight: number;
  thumbnailSvg: string;
}

export interface AttachmentShape {
  id: string;
  svgPath: string;
  paletteChannels: (keyof PaletteTokens)[];
  zOffset: number;
}

export interface Attachment {
  id: string;
  name: string;
  boneId: string;
  shapes: AttachmentShape[];
}

export interface Animation {
  id: string;
  name: string;
  durationMs: number;
  fps: number;
  loops: boolean;
  keyframeTracks: KeyframeTrack[];
}

export interface LicenseMeta {
  source: string;
  author: string;
  licenseType: LicenseType;
  aiGenerated: boolean;
  commercialUseAllowed: boolean;
  purchaseRef: string | null;
  derivativePolicy: string;
}

export interface CompatibilityRule {
  skeletonFamilies: SkeletonFamilyId[];
  species: string[];
  viewProfiles: ViewProfile[];
}

export interface Item {
  id: string;
  name: string;
  description: string;
  category: ItemCategory;
  compatibility: CompatibilityRule;
  allowedSlots: string[];
  fitProfile: string;
  paletteChannels: (keyof PaletteTokens)[];
  hasOwnAnimation: boolean;
  animationClipId: string | null;
  anchorRules: Record<string, { anchorId: string; bindMode: string }>;
  svgLayers: SvgLayer[];
  /** Multi-bone parts (v2.0+). Empty array = legacy svgLayers-only item. */
  parts?: ItemPart[];
  /** How this item's visuals are positioned. */
  coordinateMode?: CoordinateMode;
  licenseMeta: LicenseMeta;
  tags: string[];
}

export interface Keyframe {
  timeMs: number;
  transform: BoneTransform;
  easing: "linear" | "ease_in" | "ease_out" | "ease_in_out";
}

export interface KeyframeTrack {
  boneId: string;
  rotationMode?: "shortest" | "unwrapped";
  keyframes: Keyframe[];
}

export interface AnimationLayer {
  mask: LayerMask;
  tracks: KeyframeTrack[];
}

export type BoneInherit = "normal" | "noScale";
export type DepthSlot = "FAR_BACK" | "FAR_LIMB" | "BODY_BACK" | "BODY" | "CROSS_BODY" | "BODY_FRONT" | "NEAR_LIMB" | "HAND_FRONT" | "EQUIPMENT_FRONT";
export type LimbDepthState = Partial<Record<"nearUpperArm" | "nearForearm" | "nearHand" | "farUpperArm" | "farForearm" | "farHand", DepthSlot>>;

export interface AnimationClip {
  /** Independent stepped depth tracks for equipment; null restores its setup depth. */
  equipmentDepth?: {
    slotId: string;
    partId?: string;
    keyframes: { timeMs: number; facing?: "left" | "right"; slot: DepthSlot | null; occludedByBones?: string[] }[];
  }[];
  templateId?: string;
  /** Named sampling points for Animation X-Ray; not animation keyframes. */
  reviewMarkers?: { label: string; timeMs: number }[];
  /** Explicit, time-bounded exception. Never inferred from a visible/frontmost limb. */
  headOverlap?: { startMs: number; endMs: number; bones: string[]; reason: string }[];
  /** Stepped semantic segment states; each key overrides side-view defaults, never lerps depth. */
  limbDepth?: { timeMs: number; facing?: "left" | "right"; state: LimbDepthState }[];
  /**
   * Stepped draw-order keys. `raise` moves only the listed bones (with the garments and
   * held items bound to them) above another bone; everything else keeps setup depth.
   * `onlyNear` applies the raise only while that limb faces the viewer in the current view.
   * `boneOrder`/`slotOrder` are full explicit orders kept for older projects.
   */
  drawOrder?: { timeMs: number; boneOrder: string[]; slotOrder: string[]; raise?: { boneId: string; above: string; onlyNear?: boolean }[] }[];
  deform?: { partId: string; keyframes: { timeMs: number; offsets: { x: number; y: number }[] }[] }[];
  /** Stepped attachment swaps per body bone; null restores the setup drawing. */
  attachments?: { boneId: string; keyframes: { timeMs: number; name: string | null }[] }[];
  /**
   * Two-bone IK constraints solved at runtime (Spine IkConstraint). `bones` is
   * [chain root, child, effector]; targets are skeleton-space positions for the
   * effector, `rotation` its angle relative to the chain root's parent, `mix` the
   * blend over the FK keys. `bend` picks the elbow side. Named arm chains never stretch;
   * non-arm legacy chains can still opt into `stretch`. With a grip socket, targets
   * address the palm; without it they address the wrist (legacy compatibility).
   */
  ik?: { bones: [string, string, string]; bend: 1 | -1; stretch?: boolean;
    /** Arm chains keep rig lengths. Other two-bone chains can opt in explicitly. */
    fixedLength?: boolean;
    pole?: { x: number; y: number };
    gripSocket?: { x: number; y: number; rotation?: number };
    target?: { objectId: string; socketId: string };
    /** Stable chain-root X for generated profile projection; blended by IK mix, ignored by authored rigs. */
    profileRootX?: number;
    keyframes: { timeMs: number; x: number; y: number; rotation?: number; mix: number; bend?: 1 | -1; easing?: "linear" | "smooth" }[] }[];
  /** Virtual object poses survive export without equipping a weapon. Multiple hands share one pose. */
  gripObjects?: { id: string; sockets: Record<string, { x: number; y: number; rotation?: number }>;
    keyframes: { timeMs: number; x: number; y: number; rotation: number; easing?: "linear" | "smooth" | "ease_in" | "ease_out" }[] }[];
  /** Per-bone scale inheritance while this clip plays. noScale keeps the parent's rotation and position only. */
  inherit?: Record<string, BoneInherit>;
  id: string;
  name: string;
  label: string;
  skeletonFamily: SkeletonFamilyId;
  durationMs: number;
  fps: number;
  loops: boolean;
  layers: AnimationLayer[];
}

export interface AnimationState {
  id: string;
  clipId: string;
  speed: number;
  loop: boolean;
}

export interface Transition {
  id: string;
  fromStateId: string;
  toStateId: string;
  condition: string;
  durationMs: number;
  priority: number;
}

export interface StateMachine {
  id: string;
  name: string;
  skeletonFamily: SkeletonFamilyId;
  entryStateId: string;
  states: AnimationState[];
  transitions: Transition[];
}

export interface AttachmentOverride {
  /** Chibi beard follows the approved fit for the selected skull until edited. */
  tokenFitMode?: "auto" | "manual";
  anchorId: string;
  bindMode: string;
  offsetX: number;
  offsetY: number;
  rotation: number;
  scaleX: number;
  scaleY: number;
}

export interface SlotAssignment {
  slotId: string;
  itemId: string | null;
  paletteOverride: Partial<PaletteTokens>;
  attachmentOverride: Partial<AttachmentOverride>;
}

export interface StyleSet {
  id: string;
  name: string;
  label: string;
  paletteDefaults: PaletteTokens;
  strokeWeight: number;
  shadingMode: ShadingMode;
  eyeStyle: EyeStyle;
  silhouetteBias: "sharp" | "rounded";
  materialPresets: Record<string, string>;
}

export interface ExportProfile {
  id: string;
  name: string;
  frameSizeKey: "32" | "48" | "64" | "96" | "128" | "256" | "512";
  formats: ("png_sheet" | "webp_sheet" | "svg_parts" | "frame_sequence" | "entity_json" | "jpeg_preview")[];
  pivotPolicy: "center" | "feet" | "per_animation";
  outlinePadding: number;
  bgColor: string | null;
  antiAlias: boolean;
  namingTemplate: string;
  atlasMode: "per_entity" | "combined";
}

export interface SlotEditorState {
  hiddenSlotIds: string[];
  lockedSlotIds: string[];
}

export interface ProjectEditorMeta {
  slotEditorByTemplateId: Record<string, SlotEditorState>;
  spriteEditorDocuments: SpriteEditorDocument[];
  activeSpriteDocumentId?: string | null;
  activeAuthoringMode?: "asset-import" | "sprite-editor" | "body-morph" | "face-editor" | null;
  activeFaceCanvasOverlayId?: string | null;
  activeFaceCanvasTool?: FaceAuthoringTool | null;
  activeFaceCanvasFocusMode?: FaceCanvasFocusMode | null;
}

export interface Entity {
  id: string;
  name: string;
  entityType: EntityType;
  templateId: string;
  styleSetId: string;
  species: string;
  palette: PaletteTokens;
  slots: SlotAssignment[];
  /** Full-vector or assembled SVG body parts (v2.0+). */
  visuals?: EntityVisual[];
  bodyMorphs?: BodyMorphValues;
  appearance?: CharacterAppearance;
  bodyMorphPresetId?: string | null;
  bodyAuthoring?: BodyAuthoringState;
  poseOverrides?: Record<string, BoneTransform>;
  faceCustomization?: FaceCustomization;
  faceAuthoring?: FaceAuthoringState;
  /** Entity-level root transform for moving/scaling the whole entity (v2.0+). */
  rootTransform?: LocalTransform | null;
  activeAnimationClipId: string | null;
  activeStateMachineId: string | null;
  licenseMeta: LicenseMeta;
  createdAt: number;
  updatedAt: number;
}

export interface Project {
  assets?: Record<string, VisualAsset>;
  id: string;
  version: string;
  name: string;
  description: string;
  entities: Entity[];
  templates: Template[];
  items: Item[];
  itemFitProfiles: ItemFitProfile[];
  animationClips: AnimationClip[];
  stateMachines: StateMachine[];
  styleSets: StyleSet[];
  exportProfiles: ExportProfile[];
  editorMeta: ProjectEditorMeta;
  activeEntityId: string | null;
  createdAt: number;
  updatedAt: number;
}
