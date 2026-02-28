import { Grid2 } from "@mui/material";
import PostList from "./PostList.tsx";
import PostFilters from "./PostFilters.tsx";

export default function PostDashboard() {
  return (
    <Grid2
      container
      spacing={3} 
      margin={'auto'}
      display={'flex'}
      flexDirection={'column'}
      alignContent={'center'}
    >
      <PostFilters />
      <Grid2
        minWidth={'44rem'}
        maxWidth={'44rem'}
      >
        <PostList />
      </Grid2>
    </Grid2>
  );
}
