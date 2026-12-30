import { hasSearchWords } from './search-text';

describe('hasSearchWords', () => {
  it('accepts the usual Arabic spellings, marks and digits', () => {
    expect(hasSearchWords('بروتين واى', 'واي')).toBeTrue();
    expect(hasSearchWords('الاغذية الصحية', 'الأغذيه')).toBeTrue();
    expect(hasSearchWords('كرياتين 200', 'كِريـاتين ٢٠٠')).toBeTrue();
  });

  it('needs every word, in any order, and at least one letter or digit', () => {
    expect(hasSearchWords('Optimum Nutrition', 'nutrition optimum')).toBeTrue();
    expect(hasSearchWords('Optimum Nutrition', 'optimum whey')).toBeFalse();
    expect(hasSearchWords('Optimum Nutrition', '-')).toBeFalse();
    expect(hasSearchWords('Optimum Nutrition', 'ـ')).toBeFalse();
  });

  it('ignores punctuation around words and finds a symbol by itself', () => {
    expect(hasSearchWords('Gold Whey 2.5kg', '(whey), "gold" 2.5kg.')).toBeTrue();
    expect(hasSearchWords('جولد واى', '«واي»، جولد؟')).toBeTrue();
    expect(hasSearchWords('Whey 50%', '%')).toBeTrue();
    expect(hasSearchWords('Whey', '%')).toBeFalse();
  });
});
