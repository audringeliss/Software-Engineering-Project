import { useEffect, useMemo, useState } from "react";

function getColumnOptions(totalItems, maxColumns = 6) {
  if (!totalItems || totalItems <= 1) return [1];

  const factors = [];
  for (let cols = 2; cols <= Math.min(maxColumns, totalItems); cols++) {
    if (totalItems % cols === 0) {
      factors.push(cols);
    }
  }

  // Fallback if the count has no clean factors within 2..maxColumns
  return factors.length > 0 ? factors : [2, 3, 4].filter((c) => c <= totalItems);
}

export function CategoryGridSelector({ categories = [], renderCategoryCard }) {
  const columnOptions = useMemo(
    () => getColumnOptions(categories.length, 6),
    [categories.length]
  );

  // Pick a sensible default (e.g., 4 if available, otherwise largest option)
  const [columns, setColumns] = useState(() =>
    columnOptions.includes(4) ? 4 : columnOptions[columnOptions.length - 1]
  );

  // Keep selected column count valid if categories change
  useEffect(() => {
    if (!columnOptions.includes(columns)) {
      setColumns(
        columnOptions.includes(4) ? 4 : columnOptions[columnOptions.length - 1]
      );
    }
  }, [columnOptions, columns]);

  return (
    <div className="category-section">
      <div className="category-toolbar">
        <span className="columns-label">Cards per row:</span>
        <div className="column-switcher" role="group" aria-label="Categories per row">
          {columnOptions.map((option) => (
            <button
              key={option}
              type="button"
              onClick={() => setColumns(option)}
              className={columns === option ? "col-btn active" : "col-btn"}
              aria-pressed={columns === option}
            >
              {option}
            </button>
          ))}
        </div>
      </div>

      <div
        className="category-grid"
        style={{
          display: "grid",
          gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))`,
          gap: "16px",
        }}
      >
        {categories.map((category) => renderCategoryCard(category))}
      </div>
    </div>
  );
}