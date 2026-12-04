import { Category } from '../models/catalogue.models';

/** Material icon for a category, guessed from its EN/AR name. Used when no image is uploaded. */
export function categoryIcon(category: Pick<Category, 'name' | 'nameAr'>): string {
  const name = `${category.name ?? ''} ${category.nameAr ?? ''}`.toLowerCase();
  const rules: [RegExp, string][] = [
    [/weight|وزن|diet|رجيم|slim|تنحيف/, 'monitor_weight'],
    [/sport|رياض|protein|بروتين|muscle|عضل|gym/, 'fitness_center'],
    [/food|غذ|اغذ|أغذ|snack|وجب/, 'restaurant'],
    [/vitamin|فيتامين|supplement|مكمل/, 'medication'],
    [/health|صح|wellness|عافي/, 'spa'],
    [/energy|طاق/, 'bolt'],
    [/beauty|جمال|skin|بشر/, 'face_retouching_natural'],
    [/drink|مشروب|juice|عصير/, 'local_cafe'],
  ];
  return rules.find(([pattern]) => pattern.test(name))?.[1] ?? 'eco';
}
