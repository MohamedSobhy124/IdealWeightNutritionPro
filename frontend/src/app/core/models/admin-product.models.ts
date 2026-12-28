export interface AdminProductListItem {
  id: number;
  title: string;
  titleAr?: string | null;
  slug: string;
  imageUrl: string;
  price: number;
  listPrice: number;
  stockQuantity: number;
  productType: string;
  categoryName?: string;
  categoryNameAr?: string | null;
  brandName?: string;
  brandNameAr?: string | null;
  isDeleted: boolean;
  inStock: boolean;
  isNew: boolean;
  isTrending: boolean;
  expiryDate?: string | null;
}

export type AdminProductFilter =
  | 'active'
  | 'all'
  | 'deleted'
  | 'lowstock'
  | 'outofstock'
  | 'instock'
  | 'new'
  | 'trending'
  | 'expiring';

export interface AdminProductListResponse {
  items: AdminProductListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminProductOptionValue {
  id: number;
  value: string;
  valueAr: string;
  displayOrder: number;
}

export interface AdminProductOption {
  id: number;
  name: string;
  nameAr: string;
  displayOrder: number;
  values: AdminProductOptionValue[];
}

export interface AdminProductVariant {
  id: number;
  sku?: string;
  variantName?: string;
  imageUrl?: string;
  price: number;
  listPrice?: number;
  stockQuantity: number;
  minimumStockAlert: number;
  expiryDate?: string;
  isDeleted: boolean;
}

export interface AdminProductImage {
  id: number;
  imageUrl: string;
  displayOrder: number;
  imageInfo?: string;
}

/** Bilingual long-text fields shared by the create and edit screens. */
export interface AdminProductContent {
  description: string;
  descriptionAr: string;
  suggestedUse?: string | null;
  suggestedUseAr?: string | null;
  healthNotes?: string | null;
  healthNotesAr?: string | null;
  specification?: string | null;
  specificationAr?: string | null;
}

export interface AdminProductDetail extends AdminProductContent {
  id: number;
  title: string;
  titleAr: string;
  slugEn?: string | null;
  categoryId: number;
  brandId?: number | null;
  slug: string;
  imageUrl: string;
  price: number;
  listPrice: number;
  storeCost?: number | null;
  stockQuantity: number;
  minimumStockAlert: number;
  isNew: boolean;
  isTrending: boolean;
  allowFreeDelivery: boolean;
  freeDeliveryMinimumAmount: number;
  productType: string;
  categoryName?: string;
  categoryNameAr?: string | null;
  brandName?: string;
  brandNameAr?: string | null;
  isDeleted: boolean;
  expiryDate?: string | null;
  variants: AdminProductVariant[];
  images: AdminProductImage[];
  options: AdminProductOption[];
}

export interface AddAdminProductOptionRequest {
  name: string;
  nameAr: string;
  displayOrder: number;
}

export interface AddAdminProductOptionValueRequest {
  value: string;
  valueAr: string;
  displayOrder: number;
}

export interface UpdateAdminProductVariantDetailRequest {
  price: number;
  listPrice?: number;
  /** Sent only when staff changed it, together with the count they saw. */
  stockQuantity?: number;
  expectedStockQuantity?: number;
  minimumStockAlert: number;
  sku?: string;
  expiryDate?: string;
}

export interface GenerateVariantsResponse {
  created: number;
  skipped: number;
  message: string;
}

export interface RegenerateProductSlugsResponse {
  success: boolean;
  message: string;
  updatedCount: number;
  totalProducts: number;
}

export interface SetProductTypeRequest {
  productType: string;
}

export interface UpdateAdminProductVariantRequest extends UpdateAdminProductVariantDetailRequest {
  id: number;
}

export interface UpdateAdminProductRequest extends Partial<AdminProductContent> {
  title: string;
  titleAr?: string;
  slug?: string;
  categoryId?: number;
  brandId?: number | null;
  price: number;
  listPrice: number;
  storeCost?: number | null;
  /** Sent only when staff changed it, together with the count they saw. */
  stockQuantity?: number;
  expectedStockQuantity?: number;
  minimumStockAlert: number;
  isNew: boolean;
  isTrending: boolean;
  allowFreeDelivery: boolean;
  freeDeliveryMinimumAmount: number;
  isDeleted: boolean;
  expiryDate?: string | null;
  variants?: UpdateAdminProductVariantRequest[];
}

export interface CreateAdminProductRequest extends AdminProductContent {
  title: string;
  titleAr: string;
  productType?: 'Simple' | 'Variable';
  slug?: string;
  categoryId: number;
  brandId?: number;
  price: number;
  listPrice: number;
  storeCost?: number | null;
  stockQuantity: number;
  minimumStockAlert?: number;
  isNew?: boolean;
  isTrending?: boolean;
  allowFreeDelivery?: boolean;
  freeDeliveryMinimumAmount?: number;
  expiryDate?: string;
}

export interface AdminProductStatistics {
  total: number;
  active: number;
  lowStock: number;
  outOfStock: number;
  deleted: number;
  expiring: number;
}
