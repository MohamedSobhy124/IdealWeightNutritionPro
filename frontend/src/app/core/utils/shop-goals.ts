import { UiKey } from '../i18n/ui-text';
import { Category } from '../models/catalogue.models';

export interface ShopGoal {
  key: string;
  icon: string;
  titleKey: UiKey;
  leadKey: UiKey;
  /** Matched against the category's EN + AR name. */
  match: RegExp;
}

export interface ResolvedShopGoal extends ShopGoal {
  category: Category;
}

/**
 * Shopping goals, each tied to one real catalogue department. A goal is only
 * shown when a category matching it exists, so the section never links to an
 * empty or invented page. Copy describes the shopping intent only — no
 * health or results claims.
 */
const SHOP_GOALS: readonly ShopGoal[] = [
  { key: 'strength', icon: 'fitness_center', titleKey: 'goalStrengthTitle', leadKey: 'goalStrengthLead', match: /sport|رياض|protein|بروتين/i },
  { key: 'weight', icon: 'monitor_weight', titleKey: 'goalWeightTitle', leadKey: 'goalWeightLead', match: /weight|وزن/i },
  { key: 'daily', icon: 'spa', titleKey: 'goalDailyTitle', leadKey: 'goalDailyLead', match: /wellness|عافي|vitamin|فيتامين|health(?!y)/i },
  { key: 'eat', icon: 'restaurant', titleKey: 'goalEatTitle', leadKey: 'goalEatLead', match: /food|غذ|snack|وجب/i },
];

export function resolveShopGoals(categories: readonly Category[]): ResolvedShopGoal[] {
  const used = new Set<number>();
  const resolved: ResolvedShopGoal[] = [];
  for (const goal of SHOP_GOALS) {
    const category = categories.find(
      (c) => !used.has(c.id) && goal.match.test(`${c.name ?? ''} ${c.nameAr ?? ''}`),
    );
    if (!category) continue;
    used.add(category.id);
    resolved.push({ ...goal, category });
  }
  return resolved;
}
