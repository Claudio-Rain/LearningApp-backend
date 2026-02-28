import { Box, Chip } from "@mui/material";
import "react-calendar/dist/Calendar.css";
import { useStore } from "../../../lib/hooks/useStore";
import { observer } from "mobx-react-lite";
import { categories } from "../../../lib/constants/categories";

const filterOptions = categories.map(c => ({
  label: c.label,
  value: c.value
}))

const PostFilters = observer(function PostFilters() {
  const {
    postStore: { setFilter, filter },
  } = useStore();

  return (
    <Box sx={{ display: "flex", gap: 1, flexWrap: "wrap" }}>
      {filterOptions.map((option) => (
        <Chip
          key={option.value}
          label={option.label}
          variant={filter === option.value ? "filled" : "outlined"}
          onClick={() =>
            setFilter(filter === option.value ? "all" : option.value)
          }
          sx={{
            borderRadius: 1,
            px: 2,
            fontWeight: 500,
            cursor: "pointer",
          }}
        />
      ))}
    </Box>
  );
});

export default PostFilters;
