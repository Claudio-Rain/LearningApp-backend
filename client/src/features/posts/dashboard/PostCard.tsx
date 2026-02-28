import { ModeComment, Favorite } from "@mui/icons-material";
import {
  Avatar,
  Box,
  Card,
  CardHeader,
  Grid2,
  Typography,
} from "@mui/material";
import { getCustomDate } from "../../../lib/util/util";
import { Link, useNavigate } from "react-router";
import { getCategoryLabel } from "../../../lib/constants/categories";

type Props = {
  post: Post;
};

export default function PostCard({ post }: Props) {
  const navigate = useNavigate();
  function stripHtml(html: string) {
    const div = document.createElement("div");
    div.innerHTML = html;
    return div.textContent || div.innerText || "";
  }

  return (
    <Card
      onClick={() => navigate(`/posts/${post.id}`)}
      elevation={3}
      sx={{
        cursor: "pointer",
        borderRadius: 1,
        boxShadow: 0,
        px: 0,
        my: 2,
      }}
    >
      <Box
        component={Link}
        to={`/profiles/${post.authorId}`}
        display="inline-flex"
        alignItems="center"
        gap={0.5}
        sx={{ pb: 1, textDecoration: "none" }}
        onClick={(e) => e.stopPropagation()}
      >
        <Avatar sx={{ height: 20, width: 20 }} src={`${post.authorImageUrl}`} />
        <Typography
          fontSize={13}
          sx={{
            color: "grey.700",
            textDecoration: "none",
            "&:hover": {
              textDecoration: "underline",
            },
          }}
        >
          {post.authorDisplayName}
        </Typography>
      </Box>

      <Grid2 container spacing={2}>
          <Grid2  sx={{ flex: 1, minWidth: 0 }}>

          <CardHeader
            title={post.title}
            titleTypographyProps={{
              fontWeight: "bold",
            }}
            sx={{
              p: 0,
              px: 0,
            }}
          />
          <Typography
            variant="body2"
            sx={{
              display: "-webkit-box",
              WebkitLineClamp: 2,
              WebkitBoxOrient: "vertical",
              overflow: "hidden",
              textOverflow: "ellipsis",
              wordBreak: "break-word",
              overflowWrap: "anywhere",
              whiteSpace: "normal",
            }}
          >
            {stripHtml(post.content)}
          </Typography>
          <Grid2 alignItems={"center"} container spacing={2} sx={{ py: 2 }}>
            <Box>
              <Typography variant="body2">
                {getCustomDate(post.datePublished)}
              </Typography>
            </Box>
            <Box display={"flex"} alignItems={"center"} gap={0.5}>
              <Favorite fontSize="small" sx={{ color: "#6B6B6B" }}></Favorite>
              <Typography fontSize="small" sx={{ color: "#6B6B6B" }}>
                {post.numOfLikes}
              </Typography>
            </Box>
            <Box display={"flex"} alignItems={"center"} gap={0.5}>
              <ModeComment
                fontSize="small"
                sx={{ color: "#6B6B6B" }}
              ></ModeComment>
              <Typography fontSize="small" sx={{ color: "#6B6B6B" }}>
                {post.numOfComments}
              </Typography>
            </Box>
          </Grid2>
        </Grid2>
        <Grid2
          sx={{
            py: 2,
            ml: "auto",
            width: 160,
            height: 107,
            borderRadius: "2px",
            backgroundImage: post.postImageUrl
              ? `url("${post.postImageUrl}")`
              : "linear-gradient(135deg, #4A4A4A 0%, #7E7E7E 100%)",
            backgroundSize: "cover",
            backgroundPosition: "center",
            position: "relative",
          }}
        >
          {!post.postImageUrl && (
            <Box
              sx={{
                // ocupa todo el grid
                width: "100%",
                height: "100%",
                // centra el texto
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
                p: 1,
              }}
            >
              <Typography
                variant="subtitle2"
                sx={{
                  color: "#FFFFFF",
                  textAlign: "center",
                  wordBreak: "break-word",
                }}
              >
                {getCategoryLabel(post.category)}
              </Typography>
            </Box>
          )}
        </Grid2>
      </Grid2>
    </Card>
  );
}
